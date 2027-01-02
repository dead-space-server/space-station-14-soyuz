using Content.Shared.DeadSpace._Soyuz.Berserk;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client.DeadSpace._Soyuz.Berserk;

public sealed partial class AstraSignalSystem : EntitySystem
{
    private static readonly ResPath Path = new("/Textures/_DeadSpace/_Soyuz/Effects/Optimism/AstraSignal.rsi");
    [Dependency] private SpriteSystem _sprites = default!;
    private enum Layer : byte { Stage, Mode, Sparks, Flame }
    private readonly Dictionary<EntityUid, (string Stage, string? Mode, string? Sparks, bool Flame)> _shown = new();
    private readonly List<EntityUid> _expired = new();
    private float _wait;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _wait -= frameTime;
        if (_wait > 0f)
            return;
        _wait = .08f;

        _expired.Clear();
        foreach (var uid in _shown.Keys)
        {
            if (!TryComp<AstraComponent>(uid, out var a) || !Visible(uid, a))
                _expired.Add(uid);
        }
        foreach (var uid in _expired)
        {
            _shown.Remove(uid);
            if (TerminatingOrDeleted(uid) || !TryComp<SpriteComponent>(uid, out var sprite))
                continue;
            RemoveSignal(uid, sprite, Layer.Flame);
            RemoveSignal(uid, sprite, Layer.Sparks);
            RemoveSignal(uid, sprite, Layer.Mode);
            RemoveSignal(uid, sprite, Layer.Stage);
        }

        var query = EntityQueryEnumerator<AstraComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var a, out var sprite))
        {
            if (!Visible(uid, a))
                continue;
            var stage = a.Stage switch { >= 5 => "critical", >= 3 => "strain", _ => "active" };
            var mode = a.Mode switch { 2 => "cooling", 3 => "release", _ => null };
            _shown.TryGetValue(uid, out var old);
            if (old.Stage != stage || !_sprites.LayerMapTryGet((uid, sprite), Layer.Stage, out _, false))
                SetSignal(uid, sprite, Layer.Stage, stage);
            if (old.Mode != mode || mode != null && !_sprites.LayerMapTryGet((uid, sprite), Layer.Mode, out _, false))
                SetSignal(uid, sprite, Layer.Mode, mode);
            string? sparks = a.Mode == 2 ? null :
                a.Mode == 3 || a.Rage >= 75f ? "arcing" :
                a.Rage >= 40f ? "sparks" : null;
            if (old.Sparks != sparks || (sparks != null && !_sprites.LayerMapTryGet((uid, sprite), Layer.Sparks, out _, false)))
                SetSignal(uid, sprite, Layer.Sparks, sparks);
            var flame = a.Mode == 3 || (a.Mode == 1 && a.Rage >= 75f);
            if (old.Flame != flame || (flame && !_sprites.LayerMapTryGet((uid, sprite), Layer.Flame, out _, false)))
                SetSignal(uid, sprite, Layer.Flame, flame ? "flames" : null);
            _shown[uid] = (stage, mode, sparks, flame);
        }
    }

    private bool Visible(EntityUid uid, AstraComponent a) =>
        a.Installed && a.Engaged && a.Boot <= 0 && !TerminatingOrDeleted(uid) &&
        TryComp<MobStateComponent>(uid, out var mob) && mob.CurrentState != MobState.Dead;

    private void RemoveSignal(EntityUid uid, SpriteComponent sprite, Layer key)
    {
        if (_sprites.LayerMapTryGet((uid, sprite), key, out _, false))
            _sprites.RemoveLayer((uid, sprite), key);
    }

    private void SetSignal(EntityUid uid, SpriteComponent sprite, Layer key, string? state)
    {
        RemoveSignal(uid, sprite, key);
        if (state == null)
            return;
        var effect = new SpriteSpecifier.Rsi(Path, state);
        // Keep the condensation behind outer clothing and append sparks and fire above it.
        var index = key != Layer.Sparks && key != Layer.Flame && _sprites.LayerMapTryGet((uid, sprite), "outerClothing", out var coat, false)
            ? _sprites.AddLayer((uid, sprite), effect, coat)
            : _sprites.AddLayer((uid, sprite), effect);
        _sprites.LayerMapSet((uid, sprite), key, index);
        sprite.LayerSetShader(index, "unshaded");
    }
}
