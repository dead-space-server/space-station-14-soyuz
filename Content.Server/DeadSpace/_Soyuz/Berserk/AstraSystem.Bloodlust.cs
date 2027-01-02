using Content.Shared.Damage.Components;
using Content.Shared.Damage.Events;
using Content.Shared.Damage.Systems;
using Content.Shared.DeadSpace._Soyuz.Berserk;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Server.DeadSpace._Soyuz.Berserk;

// Stored on the body, independent of the implant and its removal.
[RegisterComponent]
public sealed partial class AstraTerminalPsychosisComponent : Component
{
}

public sealed partial class AstraSystem
{
    [Dependency] private SharedAudioSystem _maxTacAudio = default!;
    [Dependency] private MobStateSystem _astraMob = default!;

    private void InitializeBloodlust()
    {
        SubscribeLocalEvent<AstraTerminalPsychosisComponent, UpdateMobStateEvent>(KeepTerminalBodyDead,
            after: new[] { typeof(MobThresholdSystem) });
        SubscribeLocalEvent<AstraBodyComponent, BeforeStaminaDamageEvent>(BloodStamina);
    }

    private void KeepTerminalBodyDead(Entity<AstraTerminalPsychosisComponent> ent, ref UpdateMobStateEvent ev)
    {
        // Revive attempts can temporarily enable AllowRevives.
        ev.State = MobState.Dead;
    }

    private void Cue(EntityUid uid, AstraCue cue)
    {
        if (TryComp<ActorComponent>(uid, out var actor))
            RaiseNetworkEvent(new AstraCueEvent(GetNetEntity(uid), cue), actor.PlayerSession);
    }

    // Independent of HitIdle, which also resets when the wearer takes damage.
    private const double BloodHitWindow = 5.0;

    // Reaching 100 starts one countdown. Further gains and reductions do not reset it.
    private static void SchedulePsychosis(AstraComponent a)
    {
        if (a.Instability >= AstraRules.BloodlustThreshold && a.PsychosisIn <= 0 &&
            a.Installed && !a.Locked && a.Boot <= 0 && a.Blood <= 0)
            a.PsychosisIn = AstraRules.PsychosisDelay;
    }

    private bool TickPsychosisDelay(EntityUid uid, AstraComponent a, AstraBodyComponent b, float dt)
    {
        if (a.PsychosisIn <= 0 && a.Instability < AstraRules.BloodlustThreshold)
            return false;
        if (!a.Installed || b.Source == null || a.Locked || _astraMob.IsDead(uid))
        {
            if (a.PsychosisIn > 0)
            {
                a.PsychosisIn = 0;
                Dirty(uid, a);
            }
            return false;
        }

        // Also handle direct edits to instability, e.g. an administrator setting it to 100.
        if (a.PsychosisIn <= 0)
        {
            SchedulePsychosis(a);
            if (a.PsychosisIn > 0)
                Dirty(uid, a);
            return false;
        }
        if (a.PsychosisIn > dt + .00001)
        {
            a.PsychosisIn -= dt;
            return false;
        }

        // Keep PsychosisIn positive through Begin to suppress the normal activation cue.
        if (!a.Engaged)
        {
            a.Cooldown = a.Recovery = 0;
            Begin(uid, a, b, true);
        }
        a.PsychosisIn = 0;
        StartBloodlust(uid, a, b);
        Refresh(uid, a, b);
        return true;
    }

    private void StartBloodlust(EntityUid uid, AstraComponent a, AstraBodyComponent b)
    {
        b.BloodSeconds = 60;
        a.BloodHitSeconds = BloodHitWindow;
        a.Blood = a.Remaining = 60;
        a.Mode = 1;
        a.Phase = 0;
        a.Limiter = AstraLimiterChoice.None;
        ResetAutoStart(a, b);
        a.Heal = 0;
        if (TryComp<StaminaComponent>(uid, out var stamina) && stamina.Critical)
        {
            stamina.Critical = false;
            stamina.StaminaDamage = 0;
            stamina.NextUpdate = _time.CurTime;
            Dirty(uid, stamina);
        }
        Cue(uid, AstraCue.Blood);
        _chat.DispatchGlobalAnnouncement(
            "Внимание! На станции обнаружен киберпсихопат.\n" +
            "Не приближайтесь к нему. Укройтесь в безопасном месте.\n" +
            "Информация об угрозе передана в MaxTac.",
            "Система оповещения станции", playSound: false);
        _maxTacAudio.PlayGlobal(
            new SoundPathSpecifier("/Audio/_DeadSpace/_Soyuz/Berserk/maxtac-av.ogg"),
            Filter.Broadcast(), true);
    }

    private void BloodStamina(Entity<AstraBodyComponent> ent, ref BeforeStaminaDamageEvent ev)
    {
        if (ev.Value <= 0 || !TryComp<AstraComponent>(ent.Owner, out var a) ||
            !a.Engaged)
            return;

        if (a.Blood > 0 || TryComp<StaminaComponent>(ent.Owner, out var stamina) &&
            stamina.StaminaDamage + ev.Value * Math.Max(1f, _stamina.UniversalStaminaDamageModifier)
                >= stamina.CritThreshold)
            ev.Cancelled = true;
    }

    private bool TickBloodlust(EntityUid uid, AstraComponent a, AstraBodyComponent b, float dt)
    {
        b.BloodSeconds -= dt;
        a.BloodHitSeconds -= dt;
        if (b.BloodSeconds > .00001 && a.BloodHitSeconds > .00001)
        {
            a.Blood = (float)b.BloodSeconds;
            return true;
        }

        // A body that was already dead before expiry keeps normal revival rules.
        var terminal = !TerminatingOrDeleted(uid) && !_astraMob.IsDead(uid);
        Finish(uid, a, b);
        if (terminal && !TerminatingOrDeleted(uid) && TryComp<MobStateComponent>(uid, out var mob))
        {
            EnsureComp<AstraTerminalPsychosisComponent>(uid);
            _threshold.SetAllowRevives(uid, false);
            _threshold.SetCurrentThresholdState(uid, MobState.Dead);
            _astraMob.UpdateMobState(uid, mob, null);
        }
        return false;
    }
}
