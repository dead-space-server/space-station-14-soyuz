// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map.Components;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

public sealed partial class WinterDriftSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private IClyde _clyde = default!;

    private readonly record struct Tile(EntityUid Grid, Vector2i Position);
    private static readonly Vector2i[] Neighbours = [new(-1, 0), new(1, 0), new(0, -1), new(0, 1)];
    private readonly Dictionary<EntityUid, Tile> _positions = new();
    private readonly Dictionary<Tile, (EntityUid Uid, int Height)> _drifts = new();
    private readonly HashSet<Tile> _changed = new();
    private readonly Dictionary<(int Height, int Edges), OwnedTexture> _textures = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WinterSnowComponent, AppearanceChangeEvent>(OnAppearance);
        SubscribeLocalEvent<WinterSnowComponent, EntParentChangedMessage>(OnParentChanged);
        SubscribeLocalEvent<WinterSnowComponent, ComponentShutdown>(OnRemove);
    }

    private void OnAppearance(Entity<WinterSnowComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.AppearanceData.TryGetValue(WinterSnowVisuals.Drift, out var value) && value is int height)
            UpdateTile(ent.Owner, height);
    }

    private void OnParentChanged(Entity<WinterSnowComponent> ent, ref EntParentChangedMessage args)
    {
        if (HasComp<AppearanceComponent>(ent.Owner) &&
            _appearance.TryGetData<int>(ent.Owner, WinterSnowVisuals.Drift, out var height))
            UpdateTile(ent.Owner, height);
    }

    private void OnRemove(Entity<WinterSnowComponent> ent, ref ComponentShutdown args) => Forget(ent.Owner);

    private void Forget(EntityUid uid)
    {
        if (!_positions.Remove(uid, out var tile) || !_drifts.TryGetValue(tile, out var old) || old.Uid != uid)
            return;
        _drifts.Remove(tile);
        Invalidate(tile);
    }

    private void UpdateTile(EntityUid uid, int height)
    {
        var xform = Transform(uid);
        if (height <= 0 || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var mapGrid))
        {
            Forget(uid);
            if (TryComp<SpriteComponent>(uid, out var sprite))
                _sprites.LayerSetVisible((uid, sprite), "drift", false);
            return;
        }

        var tile = new Tile(grid, _map.CoordinatesToTile(grid, mapGrid, xform.Coordinates));
        if (_positions.TryGetValue(uid, out var previous) && previous != tile)
            Forget(uid);
        if (_drifts.TryGetValue(tile, out var old) && old.Uid == uid && old.Height == height)
            return;

        _positions[uid] = tile;
        _drifts[tile] = (uid, height);
        Invalidate(tile);
    }

    private void Invalidate(Tile tile)
    {
        _changed.Add(tile);
        foreach (var offset in Neighbours)
            _changed.Add(new Tile(tile.Grid, tile.Position + offset));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_changed.Count == 0)
            return;

        foreach (var tile in _changed)
        {
            if (!_drifts.TryGetValue(tile, out var drift) || !TryComp<SpriteComponent>(drift.Uid, out var sprite))
                continue;

            var edges = 0;
            for (var i = 0; i < Neighbours.Length; i++)
            {
                var other = new Tile(tile.Grid, tile.Position + Neighbours[i]);
                if (_drifts.TryGetValue(other, out var adjacent) && adjacent.Height >= drift.Height - 1)
                    edges |= 1 << i;
            }

            var key = (drift.Height, edges);
            if (!_textures.TryGetValue(key, out var texture))
                _textures[key] = texture = DrawDrift(drift.Height, edges);
            _sprites.LayerSetTexture((drift.Uid, sprite), "drift", texture);
            _sprites.LayerSetVisible((drift.Uid, sprite), "drift", true);
        }
        _changed.Clear();
    }

    // Seven heights and sixteen possible edge connections, shared by every snow-covered grid.
    private OwnedTexture DrawDrift(int height, int edges)
    {
        using var image = new SixLabors.ImageSharp.Image<Rgba32>(32, 64);
        var peak = height * 3.6f;
        for (var x = 0; x < 32; x++)
        {
            var u = (x - 15.5f) / 16;
            var side = (edges & (u < 0 ? 1 : 2)) == 0 ? u : u * 0.32f;
            var last = 64;
            for (var y = 31; y >= 0; y--)
            {
                var v = (y - 15.5f) / 16;
                var slope = (edges & (v > 0 ? 4 : 8)) == 0 ? v : v * 0.32f;
                var r = side * side + slope * slope;
                var rise = peak * MathF.Max(0, 1 - r * 0.88f);
                var top = 32 + y - (int) MathF.Round(rise);
                if (top >= last)
                    continue;

                var light = Math.Clamp((int) (242 - (side * 19 + slope * 43) * (0.45f + height * 0.08f)), 156, 251);
                for (var py = top; py < last; py++)
                {
                    if (rise < 0.45f)
                        continue;
                    var value = light - Math.Min(38, (py - top) * 4) + ((x * 19 ^ py * 7) % 5 - 2);
                    var frost = (255 - value) / 3;
                    image[x, py] = new Rgba32((byte) value, (byte) (value + frost / 2), (byte) (value + frost));
                }
                last = top;
            }
        }
        return _clyde.LoadTextureFromImage(image, "winter-drift");
    }

    public override void Shutdown()
    {
        foreach (var texture in _textures.Values)
            texture.Dispose();
        _textures.Clear();
        _positions.Clear();
        _drifts.Clear();
        _changed.Clear();
        base.Shutdown();
    }
}
