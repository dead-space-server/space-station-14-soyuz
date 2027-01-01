// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Numerics;
using Content.Client.Hands.Systems;
using Content.Client.CombatMode;
using Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Shared.Enums;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using SixLabors.ImageSharp.PixelFormats;
using static Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry.FleetHullComponent;

namespace Content.Client.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

public sealed partial class FleetCuttingSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private InputSystem _keys = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private CombatModeSystem _combat = default!;
    [Dependency] private SharedMapSystem _map = default!;

    private readonly Dictionary<EntityUid, OwnedTexture> _textures = new();
    private readonly FleetArcOverlay _arc = new();
    private EntityUid? _previous;
    private float _repeat;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(_arc);
        SubscribeLocalEvent<FleetHullComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<FleetHullComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<FleetHullComponent, ComponentShutdown>(OnRemove);
    }

    private void OnStartup(Entity<FleetHullComponent> ent, ref ComponentStartup args) => Render(ent);
    private void OnState(Entity<FleetHullComponent> ent, ref AfterAutoHandleStateEvent args) => Render(ent);

    private void Render(Entity<FleetHullComponent> ent)
    {
        var hull = ent.Comp;
        if (IsClientSide(ent.Owner) || hull.Cuts.Length == 0 && !hull.Isolated && !hull.Drained && !hull.Braced ||
            !TryComp<SpriteComponent>(ent.Owner, out var sprite) ||
            !_sprites.LayerMapTryGet((ent.Owner, sprite), "seam", out var layer, false))
            return;

        using var img = new SixLabors.ImageSharp.Image<Rgba32>(Side, Side);
        for (var i = 0; i < Cells; i++)
        {
            img[i % Side, i / Side] = hull.Depth(i) switch
            {
                1 => new Rgba32(141, 55, 34, 190),
                2 => new Rgba32(73, 33, 22),
                Through => new Rgba32(10, 11, 16),
                _ => default,
            };
        }

        if (hull.Engine)
        {
            for (var i = 0; i < 4; i++)
            {
                if ((hull.Mounts & 1 << i) == 0)
                    continue;
                var center = Mount(i);
                for (var y = -3; y <= 3; y++)
                for (var x = -3; x <= 3; x++)
                    img[center.X + x, center.Y + y] = new Rgba32(23, 24, 28);
            }

            for (var i = 0; i < 3; i++)
            {
                var ready = i == 0 ? hull.Isolated : i == 1 ? hull.Drained : hull.Braced;
                img[11 + i * 4, 27] = img[12 + i * 4, 27] = ready ? new Rgba32(109, 229, 168) : new Rgba32(223, 81, 49);
            }
        }

        if (_textures.TryGetValue(ent.Owner, out var texture))
            texture.SetSubImage(Vector2i.Zero, img);
        else
        {
            texture = _clyde.LoadTextureFromImage(img, "fleet-cuts");
            _textures.Add(ent.Owner, texture);
            _sprites.LayerSetTexture((ent.Owner, sprite), layer, texture);
            _sprites.LayerSetVisible((ent.Owner, sprite), layer, true);
        }
    }

    private void OnRemove(Entity<FleetHullComponent> ent, ref ComponentShutdown args)
    {
        if (!_textures.Remove(ent.Owner, out var texture))
            return;
        if (TryComp<SpriteComponent>(ent.Owner, out var sprite) &&
            _sprites.LayerMapTryGet((ent.Owner, sprite), "seam", out var layer, false))
            _sprites.LayerSetTexture((ent.Owner, sprite), layer, Texture.Transparent);
        texture.Dispose();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _arc.Advance(frameTime);
        _repeat -= frameTime;
        if (_keys.CmdStates.GetState(EngineKeyFunctions.Use) != BoundKeyState.Down ||
            _hands.GetActiveHandEntity() is not { } tool || !HasComp<FleetCutterComponent>(tool) ||
            _combat.IsInCombatMode())
        {
            _previous = null;
            return;
        }

        if (_repeat > 0)
            return;
        _repeat = 0.05f;
        var last = _previous;
        _previous = null;
        var pointer = _input.MouseScreenPosition;
        if (!pointer.IsValid)
            return;

        var aim = _eye.PixelToMap(pointer);
        if (aim.MapId == MapId.Nullspace || !_map.TryFindGridAt(aim, out var gridUid, out var grid))
            return;

        var tile = _map.CoordinatesToTile(gridUid, grid, _transform.ToCoordinates(gridUid, aim));
        foreach (var uid in _map.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (!HasComp<FleetHullComponent>(uid))
                continue;
            var point = _transform.ToCoordinates(uid, aim).Position;
            var x = (int) ((0.5f + point.X) * Side);
            var y = (int) ((0.5f - point.Y) * Side);
            if (x is < 0 or >= Side || y is < 0 or >= Side)
                continue;
            var start = _transform.GetMapCoordinates(tool);
            if (start.MapId != aim.MapId || Vector2.DistanceSquared(start.Position, aim.Position) > 9)
                return;
            _arc.Emit(start, aim.Position);
            RaiseNetworkEvent(new FleetCutEvent(GetNetEntity(uid), (byte) x, (byte) y, last != uid));
            _previous = uid;
            return;
        }
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_arc);
        foreach (var texture in _textures.Values)
            texture.Dispose();
        _textures.Clear();
        base.Shutdown();
    }
}

internal sealed class FleetArcOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;
    private readonly List<(MapCoordinates Start, Vector2 End, float Age)> _trail = new();

    public void Emit(MapCoordinates start, Vector2 end) => _trail.Add((start, end, 0));

    public void Advance(float dt)
    {
        for (var i = _trail.Count - 1; i >= 0; i--)
        {
            var (start, end, age) = _trail[i];
            if (age + dt > 0.38f)
                _trail.RemoveAt(i);
            else
                _trail[i] = (start, end, age + dt);
        }
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        foreach (var (start, end, age) in _trail)
        {
            if (start.MapId != args.MapId)
                continue;
            var alpha = (byte) (235 * (1 - age / 0.38f));
            var color = new Color(255, 104, 35, alpha);
            args.WorldHandle.DrawCircle(end, 0.05f, color);
            if (age < 0.07f)
            {
                args.WorldHandle.DrawLine(start.Position, end, new Color(244, 216, 133, 190));
                args.WorldHandle.DrawCircle(end, 0.032f, Color.White);
            }

            for (var i = 0; i < 3; i++)
            {
                var a = i * 2.1f + end.X * 7;
                var v = new Vector2(MathF.Cos(a), MathF.Sin(a) - age * 3);
                args.WorldHandle.DrawLine(end + v * age, end + v * (age + 0.04f), color);
            }
        }
    }
}
