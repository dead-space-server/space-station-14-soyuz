using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.DeadSpace._Soyuz.Berserk;
using Content.Shared.DoAfter;
using Content.Shared.Implants;
using Content.Shared.Jittering;
using Content.Shared.Rejuvenate;

namespace Content.Server.DeadSpace._Soyuz.Berserk;

[RegisterComponent]
public sealed partial class BerserkInjectorComponent : Component
{
    public DoAfterId? Attempt;
    public TimeSpan NextScream;
    public TimeSpan NextJitter;
    [DataField] public float ScreamInterval = 2.5f;
}

public sealed partial class AstraSystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;


    private void Injecting(Entity<BerserkInjectorComponent> ent, ref DoAfterAttemptEvent<ImplantEvent> ev)
    {
        if (ev.DoAfter.Args.Target is not { } target || !Alive(target))
            return;

        var now = _time.CurTime;
        var c = ent.Comp;
        if (c.Attempt != ev.DoAfter.Id)
        {
            c.Attempt = ev.DoAfter.Id;
            c.NextJitter = c.NextScream = now;
        }
        if (now >= c.NextJitter)
        {
            var progress = (now - ev.DoAfter.StartTime).TotalSeconds / Math.Max(.1, ev.DoAfter.Args.Delay.TotalSeconds);
            Shake(target, (float) Math.Clamp(progress, 0, 1));
            c.NextJitter = now + TimeSpan.FromSeconds(.25);
        }
        if (now < c.NextScream)
            return;
        _chat.TryEmoteWithChat(target, "Scream", ignoreActionBlocker: true, forceEmote: true);
        c.NextScream = now + TimeSpan.FromSeconds(Math.Max(.5f, c.ScreamInterval));
    }

    private void Shake(EntityUid target, float intensity)
    {
        _jitter.DoJitter(target, TimeSpan.FromSeconds(.32), true, 1 + 4 * intensity, 4 + 16 * intensity, true);
        if (TryComp<JitteringComponent>(target, out var jitter))
            Dirty(target, jitter);
    }

    private void Connect(EntityUid uid, AstraBodyComponent body, AstraComponent a)
    {
        var c = body.Config;
        a.EnsnareMultiplier = Math.Clamp(c.EnsnareMultiplier, 0, 1);
        a.IgnorePuddles = c.IgnorePuddles;
        if (!Alive(uid))
            return;
        var injury = new DamageSpecifier();
        injury.DamageDict["Slash"] = c.ImplantSlash;
        injury.DamageDict["Piercing"] = c.ImplantPiercing;
        Internal(uid, body, injury);
        if (!Alive(uid))
            return;
        if (c.ParalyzeDuration > 0)
            _stun.TryUpdateParalyzeDuration(uid, TimeSpan.FromSeconds(c.ParalyzeDuration));
        a.Boot = a.BootDuration = Math.Max(0, c.BootDuration);
        body.NextLaugh = Math.Min(1.5f, a.Boot * .25f);
        body.NextShake = 0;
    }

    private void BootTick(EntityUid uid, AstraBodyComponent b, AstraComponent a, float dt)
    {
        a.Boot = Math.Max(0, a.Boot - dt);
        if ((b.NextShake -= dt) <= 0 && a.Boot > 0)
        {
            Shake(uid, Math.Min(1, a.Boot / 1.5f));
            b.NextShake = .2f;
        }
        if ((b.NextLaugh -= dt) <= 0 && a.Boot > 0 && Alive(uid))
        {
            _chat.TryEmoteWithChat(uid, "Laugh", ignoreActionBlocker: true, forceEmote: true);
            b.NextLaugh = Math.Max(.5f, b.Config.EmoteInterval);
        }
        Dirty(uid, a);
    }

    private void Revived(Entity<AstraBodyComponent> ent, ref RejuvenateEvent ev)
    {
        if (!TryComp<AstraComponent>(ent, out var a))
            return;
        a.Boot = 0;
        Dirty(ent.Owner, a);
    }
}
