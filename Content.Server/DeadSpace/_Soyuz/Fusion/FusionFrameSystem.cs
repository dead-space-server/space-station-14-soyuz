// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Shared.Construction;
using Content.Shared.Construction.Components;
using Content.Shared.DeadSpace._Soyuz.Fusion;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Wires;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.DeadSpace._Soyuz.Fusion;

public sealed partial class FusionFrameSystem : EntitySystem
{
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private SharedWiresSystem _wires = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private FusionPlacementSystem _placement = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<MachineBoardComponent, BeforeRangedInteractEvent>(OnBoard);
        SubscribeLocalEvent<FusionStructureComponent, GetVerbsEvent<Verb>>(OnDeconstructionVerbs);
    }

    private void OnDeconstructionVerbs(EntityUid uid, FusionStructureComponent part, GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || args.Hands == null)
            return;

        // ConstructionSystem offers the normal start verb until someone selects the reverse path.
        var started = _construction.GetTargetNode(uid, null)?.Name == "start";
        if (args.CanAccess && !started)
            return;

        var hint = args.CanAccess
            ? Loc.GetString(NextTool(uid, part))
            : Loc.GetString("interaction-system-user-interaction-cannot-reach");
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(started ? "fusion-disassembly-continue" : "deconstructible-verb-begin-deconstruct"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/hammer_scaled.svg.192dpi.png")),
            Disabled = !args.CanAccess,
            Message = hint,
            Act = () => _popup.PopupEntity(hint, args.User, args.User),
        });
    }

    private string NextTool(EntityUid uid, FusionStructureComponent part)
    {
        if (!part.Frame)
        {
            if (!Transform(uid).Anchored)
                return "fusion-disassembly-anchor";

            return _wires.IsPanelOpen(uid) ? "fusion-disassembly-casing" : "fusion-disassembly-panel";
        }

        if (!TryComp(uid, out MachineFrameComponent? frame))
            return "fusion-disassembly-frame";

        return frame.HasBoard ? "fusion-disassembly-board" : "fusion-disassembly-cable";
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
            !machine.TryComp(out FusionStructureComponent? part, EntityManager.ComponentFactory))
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
