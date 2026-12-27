// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;
using Content.Client.Hands.Systems;
using Content.Client.CombatMode;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Shared.Input;
using Robust.Shared.Enums;
using Robust.Shared.Map;

namespace Content.Client.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

public sealed partial class WinterSpraySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private InputSystem _keys = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private CombatModeSystem _combat = default!;
    private EntityUid? _held;
    private float _repeat;
    private readonly WinterSprayOverlay _spray = new();

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(_spray);
        SubscribeNetworkEvent<WinterSprayEvent>(OnSpray);
    }

    private void OnSpray(WinterSprayEvent ev)
    {
        var start = GetCoordinates(ev.Start);
        if (!start.IsValid(EntityManager))
            return;
        var origin = _transform.ToMapCoordinates(start);
        foreach (var target in ev.Ends)
        {
            var end = GetCoordinates(target);
            if (end.IsValid(EntityManager))
                _spray.Emit(origin, _transform.ToMapCoordinates(end));
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _spray.Advance(frameTime);
        if (_keys.CmdStates.GetState(EngineKeyFunctions.Use) != BoundKeyState.Down ||
            _hands.GetActiveHandEntity() is not { } tool || !HasComp<WinterSnowblowerComponent>(tool) ||
            _combat.IsInCombatMode())
        {
            _held = null;
            return;
        }

        // The first click is handled by the normal interaction system.
        if (_held != tool)
        {
            _held = tool;
            _repeat = 0.38f;
            return;
        }
        _repeat -= frameTime;
        if (_repeat > 0)
            return;
        _repeat = 0.38f;
        var pointer = _input.MouseScreenPosition;
        if (!pointer.IsValid)
            return;
        var aim = _eye.PixelToMap(pointer);
        if (aim.MapId != MapId.Nullspace)
            RaiseNetworkEvent(new WinterRepeatSpray(GetNetCoordinates(_transform.ToCoordinates(aim))));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_spray);
        base.Shutdown();
    }
}

internal sealed class WinterSprayOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;
    private readonly List<Jet> _jets = new();
    private readonly record struct Jet(MapCoordinates Start, Vector2 End, float Time, float Flight);

    public void Emit(MapCoordinates start, MapCoordinates end)
    {
        if (start.MapId != end.MapId || _jets.Count >= 128)
            return;
        var flight = Math.Max(0.13f, Vector2.Distance(start.Position, end.Position) / 12);
        _jets.Add(new Jet(start, end.Position, 0, flight));
    }

    public void Advance(float dt)
    {
        for (var i = _jets.Count - 1; i >= 0; i--)
        {
            var jet = _jets[i];
            if (jet.Time > jet.Flight + 0.18f)
                _jets.RemoveAt(i);
            else
                _jets[i] = jet with { Time = jet.Time + dt };
        }
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        foreach (var jet in _jets)
        {
            if (jet.Start.MapId != args.MapId)
                continue;
            for (var i = 0; i < 16; i++)
            {
                var t = (jet.Time - i * 0.01f) / jet.Flight;
                if (t is < 0 or > 1)
                    continue;
                var angle = i * 2.4f;
                var scatter = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (0.09f + i * 0.016f);
                var pos = Vector2.Lerp(jet.Start.Position, jet.End + scatter, t);
                pos.Y += (1 - t) * (0.18f + t * 0.85f);
                if (i % 3 == 0)
                    args.WorldHandle.DrawCircle(pos, 0.07f + t * 0.09f, new Color(200, 222, 241, 65));
                args.WorldHandle.DrawRect(Box2.CenteredAround(pos, new Vector2(0.035f + i % 3 * 0.016f)),
                    new Color(240, 248, 255, 215));
            }
        }
    }
}
