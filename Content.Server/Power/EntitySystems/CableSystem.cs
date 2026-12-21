using Content.Server.Administration.Logs;
using Content.Server.Electrocution;
using Content.Server.Power.Components;
using Content.Server.Stack;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Robust.Shared.Map;
using CableCuttingFinishedEvent = Content.Shared.Tools.Systems.CableCuttingFinishedEvent;
using SharedToolSystem = Content.Shared.Tools.Systems.SharedToolSystem;

namespace Content.Server.Power.EntitySystems;

public sealed partial class CableSystem : EntitySystem
{
    [Dependency] private ITileDefinitionManager _tileManager = default!;
    [Dependency] private SharedToolSystem _toolSystem = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private ElectrocutionSystem _electrocutionSystem = default!;

    public override void Initialize()
    {
        base.Initialize();

        InitializeCablePlacer();

        SubscribeLocalEvent<CableComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<CableComponent, CableCuttingFinishedEvent>(OnCableCut);
        SubscribeLocalEvent<CableComponent, AnchorStateChangedEvent>(OnAnchorChanged);
    }

    private void OnInteractUsing(EntityUid uid, CableComponent cable, InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (cable.CuttingQuality != null)
        {
            args.Handled = _toolSystem.UseTool(args.Used, args.User, uid, cable.CuttingDelay, cable.CuttingQuality, new CableCuttingFinishedEvent());
        }
    }

    private void OnCableCut(EntityUid uid, CableComponent cable, DoAfterEvent args)
    {
        if (args.Cancelled || EntityManager.IsQueuedForDeletion(uid)) // DS14-Soyuz
            return;

        var xform = Transform(uid);
        var ev = new CableAnchorStateChangedEvent(xform);
        RaiseLocalEvent(uid, ref ev);

        if (_electrocutionSystem.TryDoElectrifiedAct(uid, args.User))
            return;

        _adminLogger.Add(LogType.CableCut, LogImpact.High, $"The {ToPrettyString(uid)} at {xform.Coordinates} was cut by {ToPrettyString(args.User)}.");

        Spawn(cable.CableDroppedOnCutPrototype, xform.Coordinates);
        QueueDel(uid);
    }

    // DS14-Soyuz-start
    private readonly Queue<EntityUid> _unanchoredCables = new();

    private void OnAnchorChanged(EntityUid uid, CableComponent cable, ref AnchorStateChangedEvent args)
    {
        var ev = new CableAnchorStateChangedEvent(args.Transform, args.Detaching);
        RaiseLocalEvent(uid, ref ev);

        // ReAnchor temporarily unanchors cables when moving tiles between grids.
        // Keep both network notifications, but wait for the transfer to finish before dropping a coil.
        if (!args.Anchored && !args.Detaching && !TerminatingOrDeleted(uid))
            _unanchoredCables.Enqueue(uid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        while (_unanchoredCables.TryDequeue(out var uid))
        {
            if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) ||
                !TryComp<CableComponent>(uid, out var cable))
                continue;

            var xform = Transform(uid);
            if (xform.Anchored || xform.MapID == MapId.Nullspace)
                continue;

            Spawn(cable.CableDroppedOnCutPrototype, xform.Coordinates);
            QueueDel(uid);
        }
    }
    // DS14-Soyuz-end
}
