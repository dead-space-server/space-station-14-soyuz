// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT

using System.Linq;
using Content.Server.Chat.Systems;
using Content.Server.DeadSpace.Languages;
using Content.Server.Radio;
using Content.Server.Radio.EntitySystems;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.Dataset;
using Content.Shared.DeadSpace._Soyuz.StationSpecialization;
using Content.Shared.GameTicking;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Trigger.Components;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.DeadSpace._Soyuz.MilitiaOperations;

public sealed partial class MilitiaSquadSpeechSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IConfigurationManager _configuration = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly RadioSystem _radio = default!;
    [Dependency] private readonly LanguageSystem _language = default!;
    [Dependency] private readonly ActionBlockerSystem _blocker = default!;
    [Dependency] private readonly MobStateSystem _mobs = default!;
    [Dependency] private readonly MetaDataSystem _metaData = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IRobustRandom _random = default!;

    private static readonly ProtoId<RadioChannelPrototype> DawnRadio = "Syndicate";
    private static readonly ProtoId<LocalizedDatasetPrototype> OperativeCallsigns = "NamesSyndicateNormal";
    private static readonly TimeSpan SquadInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SpeakerInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan UrgentInterval = TimeSpan.FromSeconds(0.75);
    private static readonly TimeSpan RepeatInterval = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(0.25);
    private readonly Dictionary<Guid, MilitiaSpeechSquad> _squads = new();
    private readonly HashSet<MilitiaSpeechSquad> _pending = new();
    private readonly List<MilitiaSpeechSquad> _updateSquads = new();
    private bool _enabled;
    private TimeSpan _nextUpdate;
    private MilitiaSpeechTransmission? _transmission;

    public override void Initialize()
    {
        Subs.CVar(_configuration, MilitiaSpeechCVars.Enabled, enabled =>
        {
            _enabled = enabled;
            if (enabled)
                return;
            foreach (var squad in _squads.Values)
            {
                squad.Queue.Clear();
                squad.Recent.Clear();
                squad.NextSpeech = squad.NextUrgent = TimeSpan.Zero;
                foreach (var member in squad.Members.Values)
                    member.ClearConversation();
            }
            _pending.Clear();
        }, invokeImmediately: true);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _squads.Clear();
            _pending.Clear();
            _nextUpdate = TimeSpan.Zero;
        });
        SubscribeLocalEvent<MilitiaSquadSpeechComponent, ComponentShutdown>(OnSpeakerShutdown);
        SubscribeLocalEvent<MilitiaSquadSpeechComponent, EntitySpokeEvent>(OnVoice);
        SubscribeLocalEvent<MilitiaSquadSpeechComponent, HeadsetRadioReceiveRelayEvent>(OnRadio);
        SubscribeLocalEvent<MilitiaSquadSpeechComponent, RadioSpeakerNameEvent>(OnRadioName);
    }

    internal void Register(EntityUid uid, Guid operation, int index, MilitiaOperationActorComponent actor)
    {
        if (!_squads.TryGetValue(operation, out var squad))
            _squads.Add(operation, squad = new MilitiaSpeechSquad(operation));
        var member = EnsureComp<MilitiaSquadSpeechComponent>(uid);
        member.Squad = squad;
        member.Callsign = ReserveCallsign(squad, uid, index);
        member.PreferredPhraseVariant = actor.Medic ? 2 : actor.SquadRole == MilitiaSquadRole.Support ? 1 : 0;
        squad.Members.Add(uid, member);
    }

    private string ReserveCallsign(MilitiaSpeechSquad squad, EntityUid uid, int index)
    {
        // RandomMetadata already assigned a callsign at map initialization, including for F5 spawns.
        var callsign = Name(uid);
        if (squad.Callsigns.Add(callsign))
            return callsign;

        var names = _prototypes.Index(OperativeCallsigns).Values;
        var start = _random.Next(names.Count);
        for (var offset = 0; offset < names.Count; offset++)
        {
            var candidate = Loc.GetString(names[(start + offset) % names.Count]);
            if (!squad.Callsigns.Add(candidate))
                continue;

            _metaData.SetEntityName(uid, candidate);
            return candidate;
        }

        callsign = $"{callsign}-{index + 1}";
        squad.Callsigns.Add(callsign);
        _metaData.SetEntityName(uid, callsign);
        return callsign;
    }

    private void OnSpeakerShutdown(Entity<MilitiaSquadSpeechComponent> member, ref ComponentShutdown args)
    {
        if (member.Comp.Squad is not { } squad)
            return;
        squad.Members.Remove(member.Owner);
        if (squad.Members.Count == 0)
        {
            _pending.Remove(squad);
            _squads.Remove(squad.Operation);
        }
    }

    internal void ObserveContact(EntityUid uid, EntityUid target, MapCoordinates? position, EntityUid[] visible)
    {
        if (!TrySpeaker(uid, out var member))
            return;

        var previous = member.Contact;
        var lastPosition = member.ContactPosition;
        member.Contact = target;
        member.ContactPosition = position;
        member.ContactUntil = _timing.CurTime + TimeSpan.FromSeconds(0.5);
        if (previous == target)
            return;
        if (previous.IsValid() && !visible.Contains(previous))
            Enqueue(uid, member, MilitiaSpeechKind.LostContact, previous, lastPosition);
        if (target.IsValid())
            Enqueue(uid, member, MilitiaSpeechKind.Contact, target, member.ContactPosition);
    }

    internal void Report(EntityUid uid, MilitiaSpeechKind kind, EntityUid subject = default,
        MapCoordinates? position = null, MilitiaSquadOrder? order = null)
    {
        if (TrySpeaker(uid, out var member))
            Enqueue(uid, member, kind, subject, position, order: order);
    }

    internal void StartReload(EntityUid uid)
    {
        if (!TrySpeaker(uid, out var member) || member.Squad is not { } squad || !member.Contact.IsValid())
            return;
        var now = _timing.CurTime;
        var listener = EntityUid.Invalid;
        foreach (var (other, ally) in squad.Members)
        {
            if (other == uid || ally.Contact != member.Contact || ally.ContactUntil <= now || !CanSpeak(other) ||
                !(CanHearVoice(uid, other) || TryRadio(uid, out _) && TryRadio(other, out _)))
                continue;
            if (!listener.IsValid())
                listener = other;
            if (ally.CoverTarget != member.Contact || ally.CoverUntil <= now)
                continue;
            listener = other;
            break;
        }
        member.Reload = new MilitiaSpeechCall(uid, listener, member.Contact, now + RepeatInterval);
        Enqueue(uid, member, MilitiaSpeechKind.Reloading, member.Contact, call: member.Reload);
    }

    internal void FinishReload(EntityUid uid, bool completed)
    {
        if (!TrySpeaker(uid, out var member) || member.Reload is not { State: MilitiaSpeechCallState.Active } call)
            return;
        call.State = completed ? MilitiaSpeechCallState.Completed : MilitiaSpeechCallState.Cancelled;
        if (completed && call.Announced)
            Enqueue(uid, member, MilitiaSpeechKind.Reloaded, call.Subject, call: call);
    }

    internal void HoldSector(EntityUid uid, EntityUid target)
    {
        if (!TrySpeaker(uid, out var member))
            return;
        var now = _timing.CurTime;
        if (member.CoverTarget == target && member.CoverUntil > now + UpdateInterval)
            return;
        member.CoverTarget = target;
        member.CoverUntil = now + TimeSpan.FromSeconds(0.5);
        TryAcknowledgeCover(uid, member);
    }

    internal void StopHoldingSector(EntityUid uid)
    {
        if (TrySpeaker(uid, out var member))
            member.CoverUntil = TimeSpan.Zero;
    }

    internal void RequestAid(EntityUid uid, EntityUid medic)
    {
        if (!TrySpeaker(uid, out var member) || !medic.IsValid() ||
            member.Aid is { State: MilitiaSpeechCallState.Active } current && current.Until > _timing.CurTime)
            return;
        member.Aid = new MilitiaSpeechCall(uid, medic, uid, _timing.CurTime + TimeSpan.FromSeconds(12));
        Enqueue(uid, member, MilitiaSpeechKind.Wounded, uid, call: member.Aid);
    }

    internal void Treatment(EntityUid uid, EntityUid patient, MilitiaSpeechKind kind)
    {
        if (!TrySpeaker(uid, out var member))
            return;
        if (kind == MilitiaSpeechKind.TreatmentStopped &&
            member.TreatmentStage is MilitiaSpeechKind.Treated or MilitiaSpeechKind.NoPath)
            return;
        member.TreatmentStage = kind;
        member.TreatmentVersion++;
        if (kind == MilitiaSpeechKind.TreatmentStopped)
            return;
        var call = member.HeardAid is { } heard && heard.Speaker == patient &&
            heard.Until > _timing.CurTime ? heard : null;
        Enqueue(uid, member, kind, patient, call: call, treatmentVersion: member.TreatmentVersion);
    }

    private void TryAcknowledgeCover(EntityUid uid, MilitiaSquadSpeechComponent member)
    {
        if (member.HeardReload is not { State: MilitiaSpeechCallState.Active, Acknowledged: false } call ||
            call.Until <= _timing.CurTime || member.CoverUntil <= _timing.CurTime || member.CoverTarget != call.Subject)
            return;
        call.Acknowledged = Enqueue(uid, member, MilitiaSpeechKind.Covering, call.Subject, call: call);
    }

    private bool Enqueue(EntityUid uid, MilitiaSquadSpeechComponent member, MilitiaSpeechKind kind, EntityUid subject,
        MapCoordinates? position = null, MilitiaSpeechCall? call = null, MilitiaSquadOrder? order = null, int treatmentVersion = 0)
    {
        if (member.Squad is not { } squad)
            return false;
        var now = _timing.CurTime;
        var shared = kind is MilitiaSpeechKind.Grenade or MilitiaSpeechKind.Contact or MilitiaSpeechKind.LostContact or
            MilitiaSpeechKind.UnderFire or MilitiaSpeechKind.ThroughGlass;
        var key = new MilitiaSpeechKey(kind, shared ? EntityUid.Invalid : uid, subject);
        if (squad.Recent.GetValueOrDefault(key) > now || squad.Queue.Any(line => line.Key == key && line.Expires > now))
            return false;
        var urgent = kind is MilitiaSpeechKind.Grenade or MilitiaSpeechKind.UnderFire or MilitiaSpeechKind.ThroughGlass;
        var line = new MilitiaSpeechLine(uid, key, position, call, order, treatmentVersion,
            now + (urgent ? SquadInterval : SpeakerInterval), urgent);
        if (squad.Queue.Count == MilitiaSpeechSquad.Capacity)
        {
            var removable = squad.Queue.FindIndex(existing => existing.Expires <= now || urgent && !existing.Urgent);
            if (removable < 0)
                return false;
            squad.Queue.RemoveAt(removable);
        }
        squad.Queue.Add(line);
        _pending.Add(squad);
        return true;
    }

    public override void Update(float frameTime)
    {
        if (_pending.Count == 0 || _timing.CurTime < _nextUpdate)
            return;
        var now = _timing.CurTime;
        _nextUpdate = now + UpdateInterval;
        _updateSquads.AddRange(_pending);
        try
        {
            foreach (var squad in _updateSquads)
                DispatchNext(squad, now);
        }
        finally
        {
            _updateSquads.Clear();
        }
        _pending.RemoveWhere(squad => squad.Queue.Count == 0);
    }

    private void DispatchNext(MilitiaSpeechSquad squad, TimeSpan now)
    {
        var selected = -1;
        for (var index = squad.Queue.Count - 1; index >= 0; index--)
        {
            var line = squad.Queue[index];
            if (line.Expires <= now || !squad.Members.TryGetValue(line.Speaker, out var member))
            {
                squad.Queue.RemoveAt(index);
                if (selected >= 0)
                    selected--;
                continue;
            }
            if (line.Urgent ? now < squad.NextUrgent : now < squad.NextSpeech || now < member.NextSpeech)
                continue;
            if (!CanSpeak(line.Speaker) || !StillRelevant(squad, member, line, now))
            {
                squad.Queue.RemoveAt(index);
                if (selected >= 0)
                    selected--;
                continue;
            }
            if (selected < 0 || line.Urgent || !squad.Queue[selected].Urgent)
                selected = index;
        }
        if (selected < 0)
            return;
        var chosen = squad.Queue[selected];
        squad.Queue.RemoveAt(selected);
        var speaker = squad.Members[chosen.Speaker];
        if (chosen.Urgent)
            squad.NextUrgent = now + UrgentInterval;
        squad.NextSpeech = now + SquadInterval;
        speaker.NextSpeech = now + SpeakerInterval;
        foreach (var (key, until) in squad.Recent)
        {
            if (until <= now)
                squad.Recent.Remove(key);
        }
        squad.Recent[chosen.Key] = now + RepeatInterval;
        Dispatch(squad, speaker, chosen);
    }

    private bool StillRelevant(MilitiaSpeechSquad squad, MilitiaSquadSpeechComponent member, MilitiaSpeechLine line, TimeSpan now)
    {
        if (!TryComp<MilitiaOperationActorComponent>(line.Speaker, out var actor))
            return false;
        var subject = line.Key.Subject;
        return line.Key.Kind switch
        {
            MilitiaSpeechKind.Contact => member.Contact == subject && member.ContactUntil > now &&
                Exists(subject) && !_mobs.IsIncapacitated(subject),
            MilitiaSpeechKind.LostContact => !squad.Members.Values.Any(ally => ally.Contact == subject && ally.ContactUntil > now) && Exists(subject) &&
                !_mobs.IsIncapacitated(subject),
            MilitiaSpeechKind.Grenade => HasComp<ActiveTimerTriggerComponent>(subject) && actor.Grenades.Contains(subject),
            MilitiaSpeechKind.UnderFire or MilitiaSpeechKind.ThroughGlass => actor.DamageThreatUntil > now,
            MilitiaSpeechKind.BlockedSector => actor.FireBlockedUntil > now,
            MilitiaSpeechKind.Retreating => ReferenceEquals(actor.RunningSquadOrder, line.Order),
            MilitiaSpeechKind.Reloading => actor.ReloadUntil > now && line.Call?.State == MilitiaSpeechCallState.Active,
            MilitiaSpeechKind.Reloaded => ReferenceEquals(member.Reload, line.Call) && line.Call?.State == MilitiaSpeechCallState.Completed,
            MilitiaSpeechKind.Covering => line.Call is { State: MilitiaSpeechCallState.Active } call &&
                call.Until > now && !TerminatingOrDeleted(call.Speaker) && !_mobs.IsIncapacitated(call.Speaker) &&
                member.CoverTarget == subject && member.CoverUntil > now,
            MilitiaSpeechKind.Wounded => line.Call is { } aid && ReferenceEquals(member.Aid, aid) &&
                TryComp<MilitiaOperationActorComponent>(aid.Recipient, out var medic) &&
                (medic.Patient != line.Speaker || medic.HealingDoAfter == null) &&
                !TerminatingOrDeleted(aid.Recipient) && !_mobs.IsIncapacitated(aid.Recipient),
            MilitiaSpeechKind.Approaching or MilitiaSpeechKind.Treating or MilitiaSpeechKind.Treated or MilitiaSpeechKind.NoPath =>
                member.TreatmentVersion == line.TreatmentVersion && !TerminatingOrDeleted(subject) && !_mobs.IsDead(subject),
            _ => false,
        };
    }

    private void Dispatch(MilitiaSpeechSquad squad, MilitiaSquadSpeechComponent speaker, MilitiaSpeechLine line)
    {
        if (line.Key.Kind == MilitiaSpeechKind.Approaching && speaker.HeardAid is { } aid &&
            aid.Speaker == line.Key.Subject && aid.Until > _timing.CurTime)
            line = line with { Call = aid };
        var listener = line.Key.Kind switch
        {
            MilitiaSpeechKind.Reloading or MilitiaSpeechKind.Wounded => line.Call?.Recipient ?? EntityUid.Invalid,
            MilitiaSpeechKind.Covering => line.Call!.Speaker,
            MilitiaSpeechKind.Reloaded => line.Call!.Delivered ? line.Call.Recipient : EntityUid.Invalid,
            MilitiaSpeechKind.Approaching or MilitiaSpeechKind.Treating or MilitiaSpeechKind.Treated or MilitiaSpeechKind.NoPath => line.Key.Subject,
            _ => EntityUid.Invalid,
        };
        if (listener == line.Speaker || !squad.Members.ContainsKey(listener) || TerminatingOrDeleted(listener))
            listener = EntityUid.Invalid;
        var canHear = listener.IsValid() && CanHearVoice(line.Speaker, listener);
        var voice = line.Urgent || canHear;
        if (!voice && TryRadio(line.Speaker, out var radio) && (!listener.IsValid() || TryRadio(listener, out _)))
        {
            var message = Compose(squad, speaker, line, listener);
            var transmission = new MilitiaSpeechTransmission(line, listener, radio, message);
            _transmission = transmission;
            try
            {
                _radio.SendRadioMessage(line.Speaker, message, DawnRadio, radio);
                if (line.Key.Kind == MilitiaSpeechKind.Reloading && line.Call is { } reload)
                    reload.Announced = transmission.Delivered;
            }
            finally
            {
                _transmission = null;
            }
            return;
        }
        if (!canHear)
            listener = EntityUid.Invalid;
        var local = new MilitiaSpeechTransmission(line, listener, null, Compose(squad, speaker, line, listener));
        _transmission = local;
        try
        {
            _chat.TrySendInGameICMessage(line.Speaker, local.Message, InGameICChatType.Speak,
                ChatTransmitRange.Normal, hideLog: true, checkRadioPrefix: false);
        }
        finally
        {
            _transmission = null;
        }
    }

    private void OnVoice(EntityUid uid, MilitiaSquadSpeechComponent component, EntitySpokeEvent args)
    {
        if (_transmission is not { Radio: null } sent || sent.Line.Speaker != uid || args.IsRadioSpeech)
            return;
        if (sent.Line.Key.Kind == MilitiaSpeechKind.Reloading && sent.Line.Call is { } reload)
            reload.Announced = true;
        if (sent.Listener.IsValid() && CanHearVoice(uid, sent.Listener) &&
            _language.KnowsLanguage(sent.Listener, args.LanguageId))
            Receive(sent);
    }

    private void OnRadio(Entity<MilitiaSquadSpeechComponent> entity, ref HeadsetRadioReceiveRelayEvent args)
    {
        var radio = args.RelayedEvent;
        if (_transmission is not { Radio: { } source } sent || source != radio.RadioSource ||
            sent.Line.Speaker != radio.MessageSource || radio.Channel.ID != DawnRadio.Id || sent.Message != radio.Message)
            return;
        sent.Delivered = true;
        if (sent.Listener == entity.Owner && TryRadio(entity.Owner, out _) &&
            (radio.LanguageId is not { } language || _language.KnowsLanguage(entity.Owner, language)))
            Receive(sent);
    }

    private void OnRadioName(Entity<MilitiaSquadSpeechComponent> entity, ref RadioSpeakerNameEvent args)
    {
        if (_transmission is not { Radio: not null } sent || sent.Line.Speaker != entity.Owner)
            return;
        args.Name = entity.Comp.Callsign;
        args.IsCallsign = true;
    }

    private void Receive(MilitiaSpeechTransmission sent)
    {
        if (sent.Line.Call is not { State: MilitiaSpeechCallState.Active, Delivered: false } call ||
            call.Recipient != sent.Listener || !TrySpeaker(sent.Listener, out var listener))
            return;
        switch (sent.Line.Key.Kind)
        {
            case MilitiaSpeechKind.Reloading:
                call.Delivered = true;
                listener.HeardReload = call;
                TryAcknowledgeCover(sent.Listener, listener);
                break;
            case MilitiaSpeechKind.Wounded:
                call.Delivered = true;
                listener.HeardAid = call;
                break;
        }
    }

    private bool TrySpeaker(EntityUid uid, out MilitiaSquadSpeechComponent member)
    {
        if (_enabled && TryComp<MilitiaSquadSpeechComponent>(uid, out var component))
        {
            member = component;
            return true;
        }
        member = default!;
        return false;
    }

    private bool CanSpeak(EntityUid uid)
        => !TerminatingOrDeleted(uid) && !MetaData(uid).EntityPaused && !_mobs.IsIncapacitated(uid) &&
           CompOrNull<MindContainerComponent>(uid)?.Mind == null && _blocker.CanSpeak(uid);

    private bool CanHearVoice(EntityUid speaker, EntityUid listener)
        => !TerminatingOrDeleted(listener) && !MetaData(listener).EntityPaused && !_mobs.IsIncapacitated(listener) &&
           _transform.GetMapCoordinates(speaker).InRange(_transform.GetMapCoordinates(listener), SharedChatSystem.VoiceRange);

    private bool TryRadio(EntityUid uid, out EntityUid radio)
    {
        radio = EntityUid.Invalid;
        if (!TryComp<WearingHeadsetComponent>(uid, out var wearing) ||
            !TryComp<HeadsetComponent>(wearing.Headset, out var headset) || !headset.Enabled || !headset.IsEquipped ||
            !TryComp<EncryptionKeyHolderComponent>(wearing.Headset, out var keys) || !keys.Channels.Contains(DawnRadio.Id))
            return false;
        radio = wearing.Headset;
        return true;
    }
}

[CVarDefs]
public sealed class MilitiaSpeechCVars : CVars
{
    public static readonly CVarDef<bool> Enabled = CVarDef.Create("soyuz.militia_speech.enabled", true, CVar.SERVER);
}

[RegisterComponent]
public sealed partial class MilitiaSquadSpeechComponent : Component
{
    internal MilitiaSpeechSquad? Squad;
    internal string Callsign = string.Empty;
    internal int PreferredPhraseVariant;
    internal MilitiaSpeechKind? LastPhraseKind;
    internal int LastPhraseVariant;
    internal TimeSpan NextSpeech;
    internal EntityUid Contact;
    internal MapCoordinates? ContactPosition;
    internal TimeSpan ContactUntil;
    internal MilitiaSpeechCall? Reload;
    internal MilitiaSpeechCall? Aid;
    internal MilitiaSpeechCall? HeardReload;
    internal MilitiaSpeechCall? HeardAid;
    internal EntityUid CoverTarget;
    internal TimeSpan CoverUntil;
    internal MilitiaSpeechKind TreatmentStage;
    internal int TreatmentVersion;

    internal void ClearConversation()
    {
        Contact = default;
        ContactPosition = null;
        Reload = Aid = HeardReload = HeardAid = null;
        CoverUntil = NextSpeech = TimeSpan.Zero;
    }
}

internal sealed class MilitiaSpeechSquad(Guid operation)
{
    public const int Capacity = 8;
    public readonly Guid Operation = operation;
    public readonly HashSet<string> Callsigns = new(StringComparer.Ordinal);
    public readonly Dictionary<EntityUid, MilitiaSquadSpeechComponent> Members = new();
    public readonly List<MilitiaSpeechLine> Queue = new(Capacity);
    public readonly Dictionary<MilitiaSpeechKey, TimeSpan> Recent = new();
    public TimeSpan NextSpeech;
    public TimeSpan NextUrgent;
}

internal enum MilitiaSpeechKind : byte
{
    Contact, LostContact, Grenade, UnderFire, ThroughGlass, BlockedSector, Reloading, Reloaded, Covering, Retreating,
    Wounded, Approaching, Treating, Treated, NoPath, TreatmentStopped,
}

internal enum MilitiaSpeechCallState : byte { Active, Completed, Cancelled }
internal sealed class MilitiaSpeechCall(EntityUid speaker, EntityUid recipient, EntityUid subject, TimeSpan until)
{
    public readonly EntityUid Speaker = speaker;
    public readonly EntityUid Recipient = recipient;
    public readonly EntityUid Subject = subject;
    public readonly TimeSpan Until = until;
    public MilitiaSpeechCallState State;
    public bool Announced;
    public bool Delivered;
    public bool Acknowledged;
}

internal readonly record struct MilitiaSpeechKey(MilitiaSpeechKind Kind, EntityUid Speaker, EntityUid Subject);
internal readonly record struct MilitiaSpeechLine(EntityUid Speaker, MilitiaSpeechKey Key, MapCoordinates? Position,
    MilitiaSpeechCall? Call, MilitiaSquadOrder? Order, int TreatmentVersion, TimeSpan Expires, bool Urgent);

internal sealed class MilitiaSpeechTransmission(MilitiaSpeechLine line, EntityUid listener, EntityUid? radio, string message)
{
    public readonly MilitiaSpeechLine Line = line;
    public readonly EntityUid Listener = listener;
    public readonly EntityUid? Radio = radio;
    public readonly string Message = message;
    public bool Delivered;
}
