// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Construction.Components;
using Content.Shared.Construction;
using Content.Shared.Construction.Components;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

public sealed class FusionFrameSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly FusionPlacementSystem _placement = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<MachineBoardComponent, BeforeRangedInteractEvent>(OnBoard);
    }

    private void OnBoard(EntityUid uid, MachineBoardComponent board, BeforeRangedInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target ||
            !HasComp<MachineFrameComponent>(target) || Matches(target, board))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("fusion-frame-board-mismatch"), target, args.User);
    }

    private bool Matches(EntityUid uid, MachineBoardComponent board)
    {
        TryComp(uid, out FusionStructureComponent? frame);
        if (!_prototypes.TryIndex(board.Prototype, out var machine) ||
            !machine.TryGetComponent(out FusionStructureComponent? part, EntityManager.ComponentFactory))
            return frame == null;

        return frame is { Frame: true } && frame.Kind == part.Kind;
    }

    public bool CanFinish(EntityUid uid)
    {
        return TryComp(uid, out FusionStructureComponent? part) && part.Frame &&
            TryComp(uid, out MachineFrameComponent? frame) && frame.HasBoard &&
            TryComp(frame.BoardContainer.ContainedEntities[0], out MachineBoardComponent? board) &&
            Matches(uid, board) && _placement.ValidPosition(uid, part);
    }
}

[UsedImplicitly, DataDefinition]
public sealed partial class FusionFrameReady : IGraphCondition
{
    public bool Condition(EntityUid uid, IEntityManager entityManager) =>
        entityManager.System<FusionFrameSystem>().CanFinish(uid);

    public bool DoExamine(ExaminedEvent args)
    {
        var manager = IoCManager.Resolve<IEntityManager>();
        if (!manager.TryGetComponent(args.Examined, out FusionStructureComponent? frame) ||
            manager.System<FusionPlacementSystem>().ValidPosition(args.Examined, frame))
            return false;
        args.PushText(Loc.GetString(FusionPlacementSystem.Reason(frame.Kind)));
        return true;
    }

    public IEnumerable<ConstructionGuideEntry> GenerateGuideEntry() => [];
}
