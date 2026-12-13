// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using System.Numerics;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Wires;
using Robust.Shared.Map.Components;
using static Content.Server.DeadSpace._Soyuz.Fusion.FusionPhysics;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

/// <summary>Bind the four contacts and publish only prepaid energy before each network solve.</summary>
public sealed class FusionPowerSystem : EntitySystem
{
    [Dependency] private readonly SharedMapSystem _map = default!;

    [Dependency] private readonly SharedWiresSystem _wires = default!;

    public override void Initialize()
    {
        UpdatesBefore.Add(typeof(PowerNetSystem));
    }

    public override void Update(float frameTime)
    {
        if (frameTime <= 0)
            return;

        var separators = EntityQueryEnumerator<IsotopeSeparatorComponent, PowerConsumerComponent>();
        while (separators.MoveNext(out var uid, out var s, out var power))
            power.DrawRate = s.Enabled && Transform(uid).Anchored ? s.Power : 0;

        var modules = EntityQueryEnumerator<NeutronConverterComponent, PowerSupplierComponent>();
        while (modules.MoveNext(out _, out var m, out var supply))
        {
            m.Chamber = null;
            supply.MaxSupply = 0;
        }

        var cores = EntityQueryEnumerator<FusionChamberComponent, PowerConsumerComponent, TransformComponent>();
        while (cores.MoveNext(out var uid, out var c, out var load, out var xform))
        {
            Array.Clear(c.Slots);
            var online = xform.Anchored && !_wires.IsPanelOpen(uid);
            load.DrawRate = online ? Positive(c.Demand * Mega) : 0;
            if (!online || xform.GridUid is not { } gridUid ||
                !TryComp(gridUid, out MapGridComponent? grid))
                continue;

            var center = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
            for (var i = 0; i < c.Slots.Length; i++)
            {
                var cell = center + (Vector2i) (Directions[i] * 3);
                foreach (var id in _map.GetAnchoredEntities(gridUid, grid, cell))
                {
                    if (!TryComp(id, out NeutronConverterComponent? module) || module.Chamber != null ||
                        !TryComp(id, out PowerSupplierComponent? supplier) || TerminatingOrDeleted(id) ||
                        _wires.IsPanelOpen(id))
                        continue;
                    var transform = Transform(id);
                    if (!transform.Anchored || transform.ParentUid != xform.ParentUid ||
                        !Fits(transform.LocalPosition - xform.LocalPosition, transform.LocalRotation.RotateVec(-Vector2.UnitY), i))
                        continue;

                    c.Slots[i] = id;
                    module.Chamber = uid;
                    if (module.Enabled && !module.Tripped && module.Integrity > 0 && module.Temperature < module.Critical)
                        supplier.MaxSupply = Positive(MathF.Min(module.MaxOutput, module.Pending / frameTime) * Mega);
                    break;
                }
            }
        }
    }
}
