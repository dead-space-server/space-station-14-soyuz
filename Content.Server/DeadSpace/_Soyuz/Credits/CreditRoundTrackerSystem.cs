// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.GameTicking;
using Content.Shared.DeadSpace._Soyuz.Credits;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.Credits;

public static partial class CreditRecords
{
    public const string LongestRound = "longest_round";
    public const string PeakOnline = "peak_online";
    public const string BestStreak = "best_streak";
    public const string BestWeekHours = "best_week_hours";

    public static readonly string[] All = { LongestRound, PeakOnline, BestStreak, BestWeekHours };

    public static string Title(string key) =>
        Loc.TryGetString($"credits-record-{key}", out var title) ? title : key;

    public static string Unit(string key) => key switch
    {
        PeakOnline => "players",
        BestStreak => "days",
        _ => "seconds",
    };

    public static string Format(string key, long value)
    {
        switch (Unit(key))
        {
            case "players":
                return Loc.GetString("credits-record-value-players", ("count", value));
            case "days":
                return Loc.GetString("credits-record-value-days", ("count", value));
            default:
                var span = TimeSpan.FromSeconds(value);
                return Loc.GetString("credits-record-value-time", ("hours", (int) span.TotalHours), ("minutes", span.Minutes));
        }
    }
}

public sealed partial class CreditRoundTrackerSystem : EntitySystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private CreditCommunityStore _store = default!;
    [Dependency] private CreditEventSystem _events = default!;
    [Dependency] private CreditAchievementSystem _achievements = default!;

    private sealed class Participant
    {
        public string Character = string.Empty;
        public string? Job;
        public EntityUid Mob;
    }

    private readonly Dictionary<Guid, Participant> _participants = new();
    private DateTime _roundStart = DateTime.UtcNow;
    private int _roundId;
    private int _peak;

    private const float SampleSeconds = 300f;
    private float _sampleAccum = SampleSeconds - 60f;
    private float _peakAccum;
    private long _samples;

    private readonly Dictionary<string, long> _recordValues = new();
    private bool _recordsLoaded;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawn);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
    }

    private void OnRunLevel(GameRunLevelChangedEvent ev)
    {
        if (ev.New == GameRunLevel.InRound)
        {
            _participants.Clear();
            _roundId = _ticker.RoundId;
            _roundStart = DateTime.UtcNow;
            _peak = _players.PlayerCount;
        }
        // PreRoundLobby сразу после InRound = раунд перезапустили без итогов
        else if (ev.New is GameRunLevel.PostRound or GameRunLevel.PreRoundLobby && ev.Old == GameRunLevel.InRound)
        {
            EndRound();
        }
    }

    private void OnSpawn(PlayerSpawnCompleteEvent ev)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound)
            return;

        string? job = null;
        if (ev.JobId != null && _proto.TryIndex<JobPrototype>(ev.JobId, out var jobProto))
            job = jobProto.LocalizedName;

        _participants[ev.Player.UserId.UserId] = new Participant
        {
            Character = ev.Profile.Name,
            Job = job,
            Mob = ev.Mob,
        };
    }

    public bool SoyuzTryGetCurrentShift(Guid user, out string character, out string? job)
    {
        character = string.Empty;
        job = null;

        if (_ticker.RunLevel != GameRunLevel.InRound || !_participants.TryGetValue(user, out var participant))
            return false;

        character = participant.Character;
        job = participant.Job;
        return true;
    }

    private void EndRound()
    {
        var roundId = _roundId != 0 ? _roundId : _ticker.RoundId;
        var end = DateTime.UtcNow;
        var peak = Math.Max(_peak, _players.PlayerCount);

        string? preset = null;
        if (_ticker.CurrentPreset is { } p)
            preset = Loc.TryGetString(p.ModeTitle, out var title) ? title : p.ID;

        var participants = _participants
            .Select(kv => (User: kv.Key, kv.Value.Character, kv.Value.Job,
                Survived: !Deleted(kv.Value.Mob) && _mobState.IsAlive(kv.Value.Mob)))
            .ToList();

        FinishRound(roundId, _roundStart, end, preset, peak, participants);
    }

    private async void FinishRound(int roundId, DateTime start, DateTime end, string? preset, int peak,
        List<(Guid User, string Character, string? Job, bool Survived)> participants)
    {
        try
        {
            await _store.SaveRoundAsync(roundId, start, end, preset, peak, participants);
            await BeatAsync(CreditRecords.LongestRound, (long) (end - start).TotalSeconds, Guid.Empty, roundId, preset);

            if (_cfg.GetCVar(SoyuzCreditsCCVars.FeedbackEnabled))
            {
                foreach (var (user, _, _, _) in participants)
                    _events.Publish(CreditEventKind.ShiftFeedback, user, roundId: roundId, text: preset);
            }

            await _achievements.CheckAsync(participants.Select(p => p.User).ToList());
        }
        catch (Exception e)
        {
            Log.Error($"Ошибка записи итогов раунда {roundId}: {e}");
        }
    }

    public override void Update(float frameTime)
    {
        _peakAccum += frameTime;
        if (_peakAccum >= 30f)
        {
            _peakAccum = 0f;
            _peak = Math.Max(_peak, _players.PlayerCount);
        }

        _sampleAccum += frameTime;
        if (_sampleAccum < SampleSeconds)
            return;

        _sampleAccum = 0f;
        Sample(_players.PlayerCount, _ticker.RoundId);
    }

    private async void Sample(int players, int roundId)
    {
        try
        {
            await _store.AddOnlineSampleAsync(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 300, players, roundId);

            if (++_samples % 288 == 0)
                await _store.CleanupAsync();

            await BeatAsync(CreditRecords.PeakOnline, players, Guid.Empty, roundId, null);
        }
        catch (Exception e)
        {
            Log.Error($"Ошибка записи замера онлайна: {e}");
        }
    }

    public async Task OnStreakAsync(Guid user, int best)
    {
        if (best >= 3)
            await BeatAsync(CreditRecords.BestStreak, best, user, 0, null);
    }

    public async Task OnWeekLeaderAsync(Guid user, long seconds, int week)
    {
        await BeatAsync(CreditRecords.BestWeekHours, seconds, user, 0, $"неделя с {CreditWeeks.StartOf(week):dd.MM.yyyy}");
    }

    private async Task LoadRecordsAsync()
    {
        if (_recordsLoaded)
            return;

        foreach (var r in await _store.GetRecordsAsync())
            _recordValues[r.Key] = r.Value;

        _recordsLoaded = true;
    }

    private async Task BeatAsync(string key, long value, Guid holder, int roundId, string? note)
    {
        await LoadRecordsAsync();

        if (_recordValues.TryGetValue(key, out var known) && value <= known)
            return;

        var result = await _store.TryBeatRecordAsync(key, value, holder, roundId, note);
        _recordValues[key] = value;

        if (result is not { Previous: { } previous })
            return;

        if (key == CreditRecords.PeakOnline && value < previous.Value + 3)
            return;

        var title = CreditRecords.Title(key);
        var text = Loc.GetString("credits-record-broken",
            ("title", title), ("value", CreditRecords.Format(key, value)), ("previous", CreditRecords.Format(key, previous.Value)));

        if (holder != Guid.Empty)
        {
            var name = (await _locator.LookupIdAsync(new NetUserId(holder)))?.Username;
            if (name != null)
                text += " " + Loc.GetString("credits-record-holder", ("name", name));
        }

        await _store.AddChronicleAsync("record", Loc.GetString("credits-record-chronicle-title", ("title", title)), text);
        _events.Publish(CreditEventKind.RecordBroken, holder, reason: key, text: text, amount: value);
    }
}
