// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode;
using Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using static Content.Shared.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry.FleetHullComponent;

namespace Content.Server.DeadSpace._Soyuz.TEMP_FOR_EVENT.Elfiry;

public sealed partial class FleetSalvageSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _time = default!;

    private static readonly EntProtoId Turbine = "SoyuzFleetTurbine";
    private static readonly EntProtoId Tungsten = "SheetTungsten1";
    private static readonly EntProtoId Money = "SpaceCash";
    private static readonly string Screw = "Screwing";
    private static readonly string Wrench = "Anchoring";
    private static readonly SoundSpecifier Arc = new SoundPathSpecifier("/Audio/Effects/sparks1.ogg",
        AudioParams.Default.WithVolume(-7f));

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<FleetCutEvent>(OnCut);
        SubscribeLocalEvent<FleetHullComponent, InteractUsingEvent>(Prepare);
        SubscribeLocalEvent<FleetSalvageComponent, InteractUsingEvent>(Inspect);
        SubscribeLocalEvent<FleetReceivingPadComponent, InteractHandEvent>(Receive);
    }

    private void OnCut(FleetCutEvent msg, EntitySessionEventArgs args)
    {
        if (msg.X >= Side || msg.Y >= Side || args.SenderSession.AttachedEntity is not { } user ||
            _hands.GetActiveItem(user) is not { } tool || !TryComp<FleetCutterComponent>(tool, out var cutter) ||
            _time.CurTime < cutter.NextCut)
            return;

        var now = _time.CurTime;
        var continuous = !msg.First && now - cutter.NextCut < TimeSpan.FromSeconds(0.12);
        cutter.NextCut = now + TimeSpan.FromSeconds(0.04);
        var target = GetEntity(msg.Target);
        if (!TryComp<FleetHullComponent>(target, out var hull) || hull.Released || TerminatingOrDeleted(target) ||
            !Transform(target).Anchored || _combat.IsInCombatMode(user) ||
            !_blocker.CanInteract(user, target) || !_blocker.CanUseHeldEntity(user, tool, target) ||
            !_interaction.InRangeUnobstructed(user, target, 2.25f))
        {
            cutter.LastTarget = null;
            return;
        }

        var point = new Vector2i(msg.X, msg.Y);
        var from = continuous && cutter.LastTarget == target ? cutter.LastPoint : point;
        cutter.LastPoint = point;
        cutter.LastTarget = target;
        if (now >= cutter.NextSound)
        {
            _audio.PlayPvs(Arc, target);
            cutter.NextSound = now + TimeSpan.FromSeconds(0.48);
        }

        Cut((target, hull), from, point, user);
    }

    public void Cut(Entity<FleetHullComponent> ent, Vector2i from, Vector2i to, EntityUid user)
    {
        var hull = ent.Comp;
        if (hull.Released)
            return;

        var opened = _metal.Trace(hull, from, to, out var changed);
        if (!changed)
            return;

        Dirty(ent);
        if (!opened)
            return;

        if (hull.Engine)
        {
            CheckMounts(ent, user);
            return;
        }

        if (_metal.HasOpening(hull))
            Release(ent, Tungsten, user);
    }

    private readonly FleetMetal _metal = new();

    private void CheckMounts(Entity<FleetHullComponent> ent, EntityUid user)
    {
        var hull = ent.Comp;
        for (var i = 0; i < 4; i++)
        {
            var bit = 1 << i;
            if ((hull.Mounts & bit) != 0)
                continue;

            var point = Mount(i);
            var pierced = 0;
            for (var y = point.Y - 3; y <= point.Y + 3; y++)
            for (var x = point.X - 3; x <= point.X + 3; x++)
            {
                if (hull.Depth(y * Side + x) == Through)
                    pierced++;
            }

            if (pierced < 9)
                continue;

            hull.Mounts |= (byte) bit;
            var damage = (hull.Isolated ? 0 : 5) + (hull.Drained ? 0 : 5) + (hull.Braced ? 0 : 5);
            hull.Integrity -= damage;
            _popup.PopupEntity(Loc.GetString("fleet-salvage-cut", ("damage", damage), ("quality", hull.Integrity)), ent, user);
            if (hull.Mounts == 15)
            {
                Release(ent, Turbine, user);
                return;
            }
        }
    }

    private void Release(Entity<FleetHullComponent> ent, EntProtoId result, EntityUid user)
    {
        ent.Comp.Released = true;
        var transform = Transform(ent);
        var item = EntityManager.SpawnAtPosition(result, transform.Coordinates, transform.LocalRotation);
        if (TryComp<FleetSalvageComponent>(item, out var cargo))
            cargo.Value = cargo.Value * ent.Comp.Integrity / 100;
        QueueDel(ent);
        _popup.PopupEntity(Loc.GetString(ent.Comp.Engine ? "fleet-salvage-free" : "fleet-salvage-passage"), item, user);
    }

    private void Prepare(Entity<FleetHullComponent> ent, ref InteractUsingEvent args)
    {
        var hull = ent.Comp;
        if (args.Handled || hull.Released)
            return;

        if (HasComp<FleetScannerComponent>(args.Used))
        {
            args.Handled = true;
            var report = hull.Engine
                ? Loc.GetString("fleet-salvage-report",
                    ("quality", hull.Integrity),
                    ("power", Loc.GetString(hull.Isolated ? "fleet-salvage-off" : "fleet-salvage-live")),
                    ("fuel", Loc.GetString(hull.Drained ? "fleet-salvage-off" : "fleet-salvage-fuel")),
                    ("brace", Loc.GetString(hull.Braced ? "fleet-salvage-ok" : "fleet-salvage-jack")))
                : Loc.GetString("fleet-salvage-outline");
            _popup.PopupEntity(report, ent, args.User);
            return;
        }

        if (!hull.Engine)
            return;

        string text;
        if (!hull.Isolated && _tools.HasQuality(args.Used, Screw))
        {
            hull.Isolated = true;
            text = "fleet-salvage-isolated";
        }
        else if (!hull.Drained && _tools.HasQuality(args.Used, Wrench))
        {
            hull.Drained = true;
            text = "fleet-salvage-drained";
        }
        else if (!hull.Braced && HasComp<FleetJackComponent>(args.Used) && !TerminatingOrDeleted(args.Used))
        {
            hull.Braced = true;
            QueueDel(args.Used);
            text = "fleet-salvage-braced";
        }
        else
            return;

        args.Handled = true;
        Dirty(ent);
        _popup.PopupEntity(Loc.GetString(text), ent, args.User);
    }

    private void Inspect(Entity<FleetSalvageComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<FleetScannerComponent>(args.Used))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("fleet-salvage-value", ("value", ent.Comp.Value)), ent, args.User);
    }

    private void Receive(Entity<FleetReceivingPadComponent> pad, ref InteractHandEvent args)
    {
        if (args.Handled || !Transform(pad).Anchored)
            return;

        args.Handled = true;
        var here = Transform(pad);
        foreach (var (uid, cargo) in _lookup.GetEntitiesInRange<FleetSalvageComponent>(here.Coordinates, 1.5f))
        {
            var part = Transform(uid);
            if (cargo.Redeemed || TerminatingOrDeleted(uid) || part.Anchored || part.ParentUid != here.ParentUid ||
                (part.LocalPosition - here.LocalPosition).LengthSquared() > 2.26f ||
                !_interaction.InRangeUnobstructed(pad.Owner, uid, 1.5f))
                continue;

            cargo.Redeemed = true;
            var cash = SpawnAtPosition(Money, here.Coordinates);
            _stacks.SetCount((cash, Comp<StackComponent>(cash)), cargo.Value);
            QueueDel(uid);
            _popup.PopupEntity(Loc.GetString("fleet-salvage-paid", ("value", cargo.Value)), pad, args.User);
            return;
        }

        _popup.PopupEntity(Loc.GetString("fleet-salvage-empty"), pad, args.User);
    }
}
