using System;
using System.Collections.Generic;
using System.Linq;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.DeadSpace._Soyuz.Credits;
using Content.Server.GameTicking;
using Content.Server.Mind;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared.Actions;
using Content.Shared.Chat;
using Content.Shared.DeadSpace._Soyuz.Marta;
using Content.Shared.Follower;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.DeadSpace._Soyuz.Marta;

/// <summary>
/// Наставничество Марты: запросы новичков, принятие наставником, сессия (камера подопечного, чат, метки),
/// оценка и событие о засчитанной сессии для награды
/// </summary>
public sealed partial class SoyuzMartaMentorSystem : EntitySystem
{
    private const string ObserverProto = "SoyuzMartaObserver";
    private const string CallActionProto = "SoyuzActionMartaCall";
    private const string DismissActionProto = "SoyuzActionMartaDismiss";
    private const float RoleHighlightHours = 10f;
    private const float RateWait = 60f;
    private const int MaxChatLength = 200;

    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private ICreditRepository _repo = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private FollowerSystem _follower = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private PlayTimeTrackingManager _playTime = default!;
    [Dependency] private SharedJobSystem _jobs = default!;

    private readonly Dictionary<NetUserId, double> _hours = new();
    private readonly Dictionary<NetUserId, EntityUid> _pendingSpawn = new();
    private readonly Dictionary<NetUserId, TimeSpan> _nextCall = new();
    private readonly Dictionary<int, SoyuzMartaRequest> _requests = new();
    private readonly Dictionary<NetUserId, SoyuzMartaSession> _byUser = new();
    private readonly HashSet<SoyuzMartaSession> _sessions = new();
    private readonly Dictionary<NetUserId, (SoyuzMartaSession Session, TimeSpan Expires)> _pendingRate = new();
    private readonly Dictionary<(NetUserId, int), int> _earned = new();
    private int _nextId = 1;

    private sealed class SoyuzMartaRequest
    {
        public int Id;
        public NetUserId Mentee;
        public EntityUid MenteeEntity;
        public TimeSpan Expires;
        public readonly HashSet<NetUserId> Notified = new();
    }

    private sealed class SoyuzMartaSession
    {
        public NetUserId Mentor;
        public NetUserId Mentee;
        public EntityUid MenteeEntity;
        public EntityUid Observer;
        public EntityUid MentorMind;
        public bool MentorVisiting;
        public bool MentorCreatedMind;
        public TimeSpan StartedAt;
        public TimeSpan EndedAt;
        public TimeSpan NextPing;
        public bool Reported;
        public string Role = string.Empty;
    }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawn);
        SubscribeLocalEvent<SoyuzMartaMenteeComponent, SoyuzMartaCallActionEvent>(OnCallAction);
        SubscribeLocalEvent<SoyuzMartaMenteeComponent, SoyuzMartaDismissActionEvent>(OnDismissAction);
        SubscribeLocalEvent<SoyuzMartaMenteeComponent, MobStateChangedEvent>(OnMenteeState);
        SubscribeLocalEvent<SoyuzMartaMenteeComponent, PlayerDetachedEvent>(OnMenteeDetached);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => OnRoundCleanup());

        SubscribeNetworkEvent<SoyuzMartaAcceptEvent>(OnAccept);
        SubscribeNetworkEvent<SoyuzMartaChatEvent>(OnChat);
        SubscribeNetworkEvent<SoyuzMartaPingEvent>(OnPing);
        SubscribeNetworkEvent<SoyuzMartaEndEvent>(OnEnd);
        SubscribeNetworkEvent<SoyuzMartaReportEvent>(OnReport);
        SubscribeNetworkEvent<SoyuzMartaRateEvent>(OnRate);

        _players.PlayerStatusChanged += OnStatus;

        foreach (var session in _players.Sessions)
        {
            LoadHours(session.UserId);
        }
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnStatus;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;

        foreach (var request in _requests.Values.Where(r => now >= r.Expires || Deleted(r.MenteeEntity)).ToList())
        {
            ExpireRequest(request);
        }

        foreach (var session in _sessions.Where(s => Deleted(s.MenteeEntity) || Deleted(s.Observer)).ToList())
        {
            EndSession(session, "soyuz-marta-mentor-ended-lost");
        }

        foreach (var (user, pending) in _pendingRate.Where(p => now >= p.Value.Expires).ToList())
        {
            _pendingRate.Remove(user);
            Complete(pending.Session, null);
        }
    }

    private void OnStatus(object? sender, SessionStatusEventArgs e)
    {
        switch (e.NewStatus)
        {
            case SessionStatus.Connected:
                LoadHours(e.Session.UserId);
                break;
            case SessionStatus.Disconnected:
                OnDisconnected(e.Session.UserId);
                break;
        }
    }

    private void OnDisconnected(NetUserId user)
    {
        if (_byUser.TryGetValue(user, out var session))
            EndSession(session, "soyuz-marta-mentor-ended-left");

        foreach (var request in _requests.Values.Where(r => r.Mentee == user).ToList())
        {
            ExpireRequest(request, false);
        }

        _hours.Remove(user);
        _pendingSpawn.Remove(user);
    }

    private async void LoadHours(NetUserId user)
    {
        try
        {
            var seconds = await _repo.GetPlaytimeSecondsAsync(user.UserId);
            var hours = (double) seconds / 3600.0;
            _tasks.RunOnMainThread(() => OnHoursLoaded(user, hours));
        }
        catch (Exception e)
        {
            Log.Error($"Наставничество Марты: не удалось получить время игры {user}: {e}");
        }
    }

    private void OnHoursLoaded(NetUserId user, double hours)
    {
        _hours[user] = hours;

        if (!_pendingSpawn.Remove(user, out var mob))
            return;

        if (Exists(mob) && hours < _cfg.GetCVar(SoyuzMartaMentorCVars.MenteeMaxHours))
            GrantCallAction(mob);
    }

    private void OnSpawn(PlayerSpawnCompleteEvent ev)
    {
        if (!_cfg.GetCVar(SoyuzMartaMentorCVars.Enabled))
            return;

        var user = ev.Player.UserId;
        if (!_hours.TryGetValue(user, out var hours))
        {
            _pendingSpawn[user] = ev.Mob;
            LoadHours(user);
            return;
        }

        if (hours < _cfg.GetCVar(SoyuzMartaMentorCVars.MenteeMaxHours))
            GrantCallAction(ev.Mob);
    }

    private void GrantCallAction(EntityUid mob)
    {
        var comp = EnsureComp<SoyuzMartaMenteeComponent>(mob);
        if (comp.CallAction != null || comp.DismissAction != null)
            return;

        comp.CallAction = _actions.AddAction(mob, CallActionProto);
    }

    private void SwapToDismiss(EntityUid mob)
    {
        if (!TryComp<SoyuzMartaMenteeComponent>(mob, out var comp))
            return;

        if (comp.CallAction != null)
            _actions.RemoveAction(mob, comp.CallAction);

        comp.CallAction = null;
        comp.DismissAction = _actions.AddAction(mob, DismissActionProto);
    }

    private void SwapToCall(EntityUid mob)
    {
        if (!TryComp<SoyuzMartaMenteeComponent>(mob, out var comp))
            return;

        if (comp.DismissAction != null)
            _actions.RemoveAction(mob, comp.DismissAction);

        comp.DismissAction = null;
        comp.CallAction = _actions.AddAction(mob, CallActionProto);
    }

    private void OnCallAction(Entity<SoyuzMartaMenteeComponent> ent, ref SoyuzMartaCallActionEvent args)
    {
        args.Handled = true;

        if (_players.TryGetSessionByEntity(ent, out var session))
            TryCreateRequest(session, ent);
    }

    private void OnDismissAction(Entity<SoyuzMartaMenteeComponent> ent, ref SoyuzMartaDismissActionEvent args)
    {
        args.Handled = true;

        var session = _sessions.FirstOrDefault(s => s.MenteeEntity == ent.Owner);
        if (session != null)
            EndSession(session, "soyuz-marta-mentor-ended-by-mentee");
    }

    private void OnMenteeState(Entity<SoyuzMartaMenteeComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        var session = _sessions.FirstOrDefault(s => s.MenteeEntity == ent.Owner);
        if (session != null)
            EndSession(session, "soyuz-marta-mentor-ended-dead");
    }

    private void OnMenteeDetached(Entity<SoyuzMartaMenteeComponent> ent, ref PlayerDetachedEvent args)
    {
        var session = _sessions.FirstOrDefault(s => s.MenteeEntity == ent.Owner);
        if (session != null)
            EndSession(session, "soyuz-marta-mentor-ended-ghost");
    }

    private void OnRoundCleanup()
    {
        foreach (var session in _sessions.ToList())
        {
            EndSession(session, "soyuz-marta-mentor-ended-round");
        }

        foreach (var request in _requests.Values.ToList())
        {
            ExpireRequest(request, false);
        }

        _nextCall.Clear();
        _pendingSpawn.Clear();
    }

    private void TryCreateRequest(ICommonSession session, EntityUid mob)
    {
        var user = session.UserId;
        var now = _timing.CurTime;

        if (!_cfg.GetCVar(SoyuzMartaMentorCVars.Enabled))
            return;

        if (_byUser.ContainsKey(user) || _requests.Values.Any(r => r.Mentee == user))
        {
            Say(session, Loc.GetString("soyuz-marta-mentor-busy"));
            return;
        }

        if (!_hours.TryGetValue(user, out var hours))
        {
            LoadHours(user);
            Say(session, Loc.GetString("soyuz-marta-mentor-retry"));
            return;
        }

        if (hours >= _cfg.GetCVar(SoyuzMartaMentorCVars.MenteeMaxHours))
        {
            Say(session, Loc.GetString("soyuz-marta-mentor-experienced"));
            return;
        }

        if (_nextCall.TryGetValue(user, out var next) && now < next)
        {
            var left = (int) Math.Ceiling((next - now).TotalMinutes);
            Say(session, Loc.GetString("soyuz-marta-mentor-cooldown", ("minutes", left)));
            return;
        }

        TryGetRole(mob, out var role, out var tracker);

        var request = new SoyuzMartaRequest
        {
            Id = _nextId++,
            Mentee = user,
            MenteeEntity = mob,
            Expires = now + TimeSpan.FromSeconds(_cfg.GetCVar(SoyuzMartaMentorCVars.RequestLifetime)),
        };

        var ttl = (int) _cfg.GetCVar(SoyuzMartaMentorCVars.RequestLifetime);
        foreach (var candidate in _players.Sessions)
        {
            if (!CanMentor(candidate, user))
                continue;

            var roleHours = tracker == null ? 0.0 : _playTime.GetPlayTimeForTracker(candidate, tracker).TotalHours;
            var highlight = roleHours >= RoleHighlightHours;
            RaiseNetworkEvent(new SoyuzMartaRequestNotifyEvent(request.Id, session.Name, role, roleHours, highlight, ttl), candidate);
            request.Notified.Add(candidate.UserId);
        }

        if (request.Notified.Count == 0)
        {
            Say(session, Loc.GetString("soyuz-marta-mentor-nobody"));
            return;
        }

        _requests[request.Id] = request;
        _nextCall[user] = now + TimeSpan.FromSeconds(_cfg.GetCVar(SoyuzMartaMentorCVars.CallCooldown));
        Say(session, Loc.GetString("soyuz-marta-mentor-sent"));
        _popup.PopupEntity(Loc.GetString("soyuz-marta-mentor-sent"), mob, mob);
    }

    private bool CanMentor(ICommonSession session, NetUserId mentee)
    {
        if (session.UserId == mentee || _byUser.ContainsKey(session.UserId))
            return false;

        if (_admin.IsAdmin(session))
            return true;

        if (!_hours.TryGetValue(session.UserId, out var hours) || hours < _cfg.GetCVar(SoyuzMartaMentorCVars.MentorMinHours))
            return false;

        var attached = session.AttachedEntity;
        return attached == null || HasComp<GhostComponent>(attached.Value);
    }

    private bool TryGetRole(EntityUid mob, out string role, out string? tracker)
    {
        role = Loc.GetString("soyuz-marta-mentor-role-unknown");
        tracker = null;

        if (!_mind.TryGetMind(mob, out var mindId, out _))
            return false;

        if (!_jobs.MindTryGetJob(mindId, out var job))
            return false;

        role = job.LocalizedName;
        tracker = job.PlayTimeTracker.ToString();
        return true;
    }

    private void ExpireRequest(SoyuzMartaRequest request, bool tellMentee = true)
    {
        _requests.Remove(request.Id);

        foreach (var user in request.Notified)
        {
            if (_players.TryGetSessionById(user, out var session))
                RaiseNetworkEvent(new SoyuzMartaRequestClosedEvent(request.Id), session);
        }

        _nextCall.Remove(request.Mentee);

        if (tellMentee && _players.TryGetSessionById(request.Mentee, out var mentee))
            Say(mentee, Loc.GetString("soyuz-marta-mentor-expired"));
    }

    private void OnAccept(SoyuzMartaAcceptEvent ev, EntitySessionEventArgs args)
    {
        var mentor = args.SenderSession;
        if (!_requests.TryGetValue(ev.Id, out var request) || !CanMentor(mentor, request.Mentee))
            return;

        _requests.Remove(request.Id);

        foreach (var user in request.Notified.Where(u => u != mentor.UserId))
        {
            if (_players.TryGetSessionById(user, out var other))
                RaiseNetworkEvent(new SoyuzMartaRequestClosedEvent(request.Id), other);
        }

        if (Deleted(request.MenteeEntity) || !_players.TryGetSessionById(request.Mentee, out var mentee))
            return;

        StartSession(request, mentor, mentee);
    }

    private void StartSession(SoyuzMartaRequest request, ICommonSession mentor, ICommonSession mentee)
    {
        TryGetRole(request.MenteeEntity, out var role, out _);

        var observer = Spawn(ObserverProto, Transform(request.MenteeEntity).Coordinates);
        EnsureComp<SoyuzMartaObserverComponent>(observer).Mentee = request.MenteeEntity;

        var session = new SoyuzMartaSession
        {
            Mentor = mentor.UserId,
            Mentee = mentee.UserId,
            MenteeEntity = request.MenteeEntity,
            Observer = observer,
            StartedAt = _timing.CurTime,
            Role = role,
        };

        AttachMentor(mentor, session);
        _follower.StartFollowingEntity(observer, request.MenteeEntity);

        _sessions.Add(session);
        _byUser[mentor.UserId] = session;
        _byUser[mentee.UserId] = session;
        SwapToDismiss(request.MenteeEntity);

        RaiseNetworkEvent(new SoyuzMartaSessionEvent(true, true, mentee.Name, role), mentor);
        RaiseNetworkEvent(new SoyuzMartaSessionEvent(true, false, mentor.Name, role), mentee);
        Say(mentor, Loc.GetString("soyuz-marta-mentor-started-mentor", ("name", mentee.Name), ("role", role)));
        Say(mentee, Loc.GetString("soyuz-marta-mentor-started-mentee"));
        Log.Info($"Наставничество Марты: {mentor.Name} -> {mentee.Name} ({role})");
    }

    private void AttachMentor(ICommonSession mentor, SoyuzMartaSession session)
    {
        if (_mind.TryGetMind(mentor, out var mindId, out var mind))
        {
            session.MentorMind = mindId;
            session.MentorVisiting = true;
            _mind.Visit(mindId, session.Observer, mind);
            return;
        }

        var created = _mind.CreateMind(mentor.UserId);
        session.MentorMind = created.Owner;
        session.MentorCreatedMind = true;
        _mind.TransferTo(created.Owner, session.Observer);
    }

    private void DetachMentor(SoyuzMartaSession session)
    {
        _players.TryGetSessionById(session.Mentor, out var mentor);

        if (session.MentorVisiting && Exists(session.MentorMind))
        {
            _mind.UnVisit(session.MentorMind);
        }
        else if (session.MentorCreatedMind)
        {
            if (Exists(session.MentorMind))
                _mind.WipeMind(session.MentorMind);

            if (mentor != null)
                _ticker.Respawn(mentor);
        }

        if (Exists(session.Observer))
            Del(session.Observer);
    }

    private void EndSession(SoyuzMartaSession session, string reasonKey)
    {
        if (!_sessions.Remove(session))
            return;

        _byUser.Remove(session.Mentor);
        _byUser.Remove(session.Mentee);
        session.EndedAt = _timing.CurTime;

        DetachMentor(session);

        if (Exists(session.MenteeEntity))
            SwapToCall(session.MenteeEntity);

        if (_players.TryGetSessionById(session.Mentor, out var mentor))
        {
            RaiseNetworkEvent(new SoyuzMartaSessionEvent(false, true, string.Empty, string.Empty), mentor);
            Say(mentor, Loc.GetString(reasonKey));
        }

        _players.TryGetSessionById(session.Mentee, out var mentee);
        if (mentee != null)
        {
            RaiseNetworkEvent(new SoyuzMartaSessionEvent(false, false, string.Empty, string.Empty), mentee);
            Say(mentee, Loc.GetString(reasonKey));
        }

        if (session.Reported)
            return;

        var longEnough = session.EndedAt - session.StartedAt >= TimeSpan.FromSeconds(_cfg.GetCVar(SoyuzMartaMentorCVars.MinSessionSeconds));
        if (mentee != null && longEnough)
        {
            _pendingRate[session.Mentee] = (session, _timing.CurTime + TimeSpan.FromSeconds(RateWait));
            RaiseNetworkEvent(new SoyuzMartaRateRequestEvent(), mentee);
            return;
        }

        Complete(session, null);
    }

    private void Complete(SoyuzMartaSession session, bool? good)
    {
        var duration = session.EndedAt - session.StartedAt;
        var minimum = TimeSpan.FromSeconds(_cfg.GetCVar(SoyuzMartaMentorCVars.MinSessionSeconds));

        if (session.Reported || good == false || duration < minimum)
            return;

        var amount = ClaimReward(session.Mentor);
        if (_players.TryGetSessionById(session.Mentor, out var mentor))
        {
            var key = amount > 0 ? "soyuz-marta-mentor-reward" : "soyuz-marta-mentor-reward-cap";
            Say(mentor, Loc.GetString(key, ("amount", amount)));
        }

        RaiseLocalEvent(new SoyuzMartaSessionCompletedEvent(session.Mentor, session.Mentee, amount, duration));
    }

    private int ClaimReward(NetUserId mentor)
    {
        var reward = _cfg.GetCVar(SoyuzMartaMentorCVars.RewardCredits);
        var cap = _cfg.GetCVar(SoyuzMartaMentorCVars.DailyRewardCap);
        var key = (mentor, (int) (DateTime.UtcNow - DateTime.UnixEpoch).TotalDays);

        _earned.TryGetValue(key, out var earned);
        var amount = Math.Max(0, Math.Min(reward, cap - earned));
        if (amount > 0)
            _earned[key] = earned + amount;

        return amount;
    }

    private void OnEnd(SoyuzMartaEndEvent ev, EntitySessionEventArgs args)
    {
        if (!_byUser.TryGetValue(args.SenderSession.UserId, out var session))
            return;

        var key = args.SenderSession.UserId == session.Mentor
            ? "soyuz-marta-mentor-ended-by-mentor"
            : "soyuz-marta-mentor-ended-by-mentee";

        EndSession(session, key);
    }

    private void OnReport(SoyuzMartaReportEvent ev, EntitySessionEventArgs args)
    {
        if (!_byUser.TryGetValue(args.SenderSession.UserId, out var session) || args.SenderSession.UserId != session.Mentee)
            return;

        session.Reported = true;

        var mentorName = _players.TryGetSessionById(session.Mentor, out var mentor) ? mentor.Name : session.Mentor.ToString();
        _chat.SendAdminAlert(Loc.GetString("soyuz-marta-mentor-report-admin", ("mentee", args.SenderSession.Name), ("mentor", mentorName)));
        Log.Warning($"Наставничество Марты: жалоба {args.SenderSession.Name} на {mentorName}");

        EndSession(session, "soyuz-marta-mentor-ended-reported");
    }

    private void OnRate(SoyuzMartaRateEvent ev, EntitySessionEventArgs args)
    {
        if (_pendingRate.Remove(args.SenderSession.UserId, out var pending))
            Complete(pending.Session, ev.Good);
    }

    private void OnChat(SoyuzMartaChatEvent ev, EntitySessionEventArgs args)
    {
        Relay(args.SenderSession, ev.Text);
    }

    public void Relay(ICommonSession? sender, string text)
    {
        if (sender == null || !_byUser.TryGetValue(sender.UserId, out var session))
            return;

        text = text.Trim();
        if (text.Length == 0)
            return;

        if (text.Length > MaxChatLength)
            text = text[..MaxChatLength];

        var fromMentor = sender.UserId == session.Mentor;
        var otherId = fromMentor ? session.Mentee : session.Mentor;
        if (!_players.TryGetSessionById(otherId, out var other))
            return;

        Log.Info($"Наставничество Марты: {sender.Name} -> {other.Name}: {text}");

        if (fromMentor)
        {
            SayFrom(other, Loc.GetString("soyuz-marta-mentor-prefix"), text, "#b69cff", 14);
            SayFrom(sender, Loc.GetString("soyuz-marta-mentor-prefix-you"), text, "#8f7ad6", 12);
        }
        else
        {
            SayFrom(other, Loc.GetString("soyuz-marta-mentor-prefix-mentee", ("name", sender.Name)), text, "#d6c9ff", 12);
            SayFrom(sender, Loc.GetString("soyuz-marta-mentor-prefix-you"), text, "#8f7ad6", 12);
        }
    }

    private void OnPing(SoyuzMartaPingEvent ev, EntitySessionEventArgs args)
    {
        if (!_byUser.TryGetValue(args.SenderSession.UserId, out var session) || args.SenderSession.UserId != session.Mentor)
            return;

        var now = _timing.CurTime;
        if (now < session.NextPing || Deleted(session.MenteeEntity))
            return;

        var target = _transform.ToMapCoordinates(GetCoordinates(ev.Coordinates));
        var origin = _transform.GetMapCoordinates(session.MenteeEntity);
        if (target.MapId != origin.MapId || (target.Position - origin.Position).Length() > _cfg.GetCVar(SoyuzMartaMentorCVars.PingMaxDistance))
            return;

        session.NextPing = now + TimeSpan.FromSeconds(_cfg.GetCVar(SoyuzMartaMentorCVars.PingCooldown));

        var marker = new SoyuzMartaMarkerEvent(ev.Coordinates);
        if (_players.TryGetSessionById(session.Mentee, out var mentee))
            RaiseNetworkEvent(marker, mentee);

        RaiseNetworkEvent(marker, args.SenderSession);
    }

    private void Say(ICommonSession session, string text)
    {
        SayFrom(session, Loc.GetString("soyuz-marta-mentor-prefix"), text, "#b69cff", 14);
    }

    private void SayFrom(ICommonSession to, string prefix, string text, string color, int size)
    {
        var safe = FormattedMessage.EscapeText(text);
        var wrapped = $"[color={color}][font size={size}][bold]{FormattedMessage.EscapeText(prefix)}[/bold] {safe}[/font][/color]";
        _chat.ChatMessageToOne(ChatChannel.Server, text, wrapped, default, false, to.Channel);
    }
}
