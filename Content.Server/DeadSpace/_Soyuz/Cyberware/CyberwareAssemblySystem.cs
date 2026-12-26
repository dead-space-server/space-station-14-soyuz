// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using System.Linq;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Shared.Construction;
using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Content.Shared.Destructible;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.DeadSpace._Soyuz.Cyberware;

public sealed partial class SoyuzCyberwareAssemblySystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    private static readonly SoundSpecifier SoyuzSolderSound = new SoundPathSpecifier("/Audio/Effects/sparks4.ogg");

    public override void Initialize()
    {
        SubscribeLocalEvent<SoyuzCyberwareBlueprintComponent, MapInitEvent>(SoyuzOnBlueprintMapInit);
        SubscribeLocalEvent<SoyuzCyberwareAssemblyTableComponent, ComponentInit>(SoyuzOnInit);
        SubscribeLocalEvent<SoyuzCyberwareAssemblyTableComponent, InteractUsingEvent>(SoyuzOnInteractUsing);
        SubscribeLocalEvent<SoyuzCyberwareAssemblyTableComponent, BoundUIOpenedEvent>(SoyuzOnUiOpened);
        SubscribeLocalEvent<SoyuzCyberwareAssemblyTableComponent, SoyuzCyberwareSolderMessage>(SoyuzOnSolder);
        SubscribeLocalEvent<SoyuzCyberwareAssemblyTableComponent, SoyuzCyberwareDraftMessage>(SoyuzOnDraft);
        SubscribeLocalEvent<SoyuzCyberwareAssemblyTableComponent, SoyuzCyberwareRepeatSchemeMessage>(SoyuzOnRepeat);
        SubscribeLocalEvent<SoyuzCyberwareAssemblyTableComponent, SoyuzCyberwareEjectBlueprintMessage>(SoyuzOnEjectBlueprint);
        SubscribeLocalEvent<SoyuzCyberwareAssemblyTableComponent, SoyuzCyberwareEjectPartsMessage>(SoyuzOnEjectParts);
        SubscribeLocalEvent<SoyuzCyberwareAssemblyTableComponent, MachineDeconstructedEvent>(SoyuzOnDeconstructed);
        SubscribeLocalEvent<SoyuzCyberwareAssemblyTableComponent, DestructionEventArgs>(SoyuzOnDestroyed);
    }

    private void SoyuzOnBlueprintMapInit(Entity<SoyuzCyberwareBlueprintComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Burnt.Count > 0)
            return;

        var source = SoyuzCyberwareBoard.SoyuzSource(ent.Comp.Height);
        var free = new List<Vector2i>();

        for (var x = 0; x < ent.Comp.Width; x++)
        {
            for (var y = 0; y < ent.Comp.Height; y++)
            {
                var cell = new Vector2i(x, y);

                // Клетки у разъёма всегда обычные, иначе плату можно не запитать.
                if (Math.Abs(x - source.X) + Math.Abs(y - source.Y) > 1)
                    free.Add(cell);
            }
        }

        SoyuzScatter(free, ent.Comp.Burnt, ent.Comp.BurntCount);
        SoyuzScatter(free, ent.Comp.Gold, ent.Comp.GoldCount);
        SoyuzScatter(free, ent.Comp.HotCells, ent.Comp.HotCount);
    }

    private void SoyuzScatter(List<Vector2i> free, List<Vector2i> target, int count)
    {
        for (var i = 0; i < count && free.Count > 0; i++)
        {
            target.Add(_random.PickAndTake(free));
        }
    }

    private void SoyuzOnInit(Entity<SoyuzCyberwareAssemblyTableComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, SoyuzCyberwareAssemblyTableComponent.BlueprintContainerId);
    }

    private void SoyuzOnInteractUsing(Entity<SoyuzCyberwareAssemblyTableComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<SoyuzCyberwareBlueprintComponent>(args.Used))
        {
            args.Handled = true;
            var slot = _container.EnsureContainer<ContainerSlot>(ent, SoyuzCyberwareAssemblyTableComponent.BlueprintContainerId);

            if (slot.ContainedEntity != null || !_container.Insert(args.Used, slot))
            {
                _popup.PopupEntity(Loc.GetString("soyuz-assembly-blueprint-busy"), ent, args.User);
                return;
            }
        }
        else if ((HasComp<SoyuzCyberwareChipComponent>(args.Used) || HasComp<SoyuzCyberwareBlankComponent>(args.Used))
                 && MetaData(args.Used).EntityPrototype is { } proto)
        {
            args.Handled = true;
            var id = new EntProtoId(proto.ID);
            ent.Comp.Stock[id] = ent.Comp.Stock.GetValueOrDefault(id) + 1;
            _popup.PopupEntity(Loc.GetString("soyuz-assembly-part-loaded", ("name", Name(args.Used))), ent, args.User);
            QueueDel(args.Used);
        }
        else
        {
            return;
        }

        SoyuzUpdateUi(ent);
    }

    private void SoyuzOnUiOpened(Entity<SoyuzCyberwareAssemblyTableComponent> ent, ref BoundUIOpenedEvent args)
    {
        SoyuzUpdateUi(ent);
    }

    private void SoyuzOnSolder(EntityUid uid, SoyuzCyberwareAssemblyTableComponent comp, SoyuzCyberwareSolderMessage msg)
    {
        SoyuzAssemble((uid, comp), msg.Actor, msg.Placements, false);
    }

    // Состояние в ответ не отправляется, чтобы запоздавший ответ не откатил свежие клики.
    private void SoyuzOnDraft(EntityUid uid, SoyuzCyberwareAssemblyTableComponent comp, SoyuzCyberwareDraftMessage msg)
    {
        if (SoyuzGetBlueprint(uid) is not { } blueprint
            || msg.Placements.Count > blueprint.Comp.Width * blueprint.Comp.Height)
            return;

        foreach (var placement in msg.Placements)
        {
            if (!_proto.TryIndex<EntityPrototype>(placement.Chip, out var proto)
                || !proto.TryGetComponent<SoyuzCyberwareChipComponent>(out _, EntityManager.ComponentFactory))
                return;
        }

        blueprint.Comp.Draft = new List<SoyuzCyberwarePlacement>(msg.Placements);
    }

    private void SoyuzOnRepeat(EntityUid uid, SoyuzCyberwareAssemblyTableComponent comp, SoyuzCyberwareRepeatSchemeMessage msg)
    {
        if (SoyuzGetBlueprint(uid) is { } blueprint && blueprint.Comp.Scheme.Count > 0)
            SoyuzAssemble((uid, comp), msg.Actor, new List<SoyuzCyberwarePlacement>(blueprint.Comp.Scheme), true);
    }

    private void SoyuzAssemble(Entity<SoyuzCyberwareAssemblyTableComponent> ent, EntityUid user, List<SoyuzCyberwarePlacement> placements, bool fromScheme)
    {
        if (!this.IsPowered(ent, EntityManager) || SoyuzGetBlueprint(ent) is not { } blueprint)
            return;

        var board = blueprint.Comp;

        if (placements.Count == 0 || placements.Count > board.Width * board.Height)
            return;

        var placed = new List<SoyuzCyberwarePlaced>();
        var needed = new Dictionary<EntProtoId, int>();

        foreach (var placement in placements)
        {
            if (!_proto.TryIndex<EntityPrototype>(placement.Chip, out var proto)
                || !proto.TryGetComponent<SoyuzCyberwareChipComponent>(out var chip, EntityManager.ComponentFactory))
                return;

            placed.Add(new SoyuzCyberwarePlaced(chip, placement.Position, placement.Rotation));
            needed[placement.Chip] = needed.GetValueOrDefault(placement.Chip) + 1;
        }

        var spec = new SoyuzCyberwareBoardSpec(board.Width, board.Height, board.Target, board.Power, board.Burnt, board.Gold, board.HotCells);

        if (!SoyuzCyberwareBoard.SoyuzEvaluate(spec, placed, out var result))
            return;

        if (result.Overloaded)
        {
            _popup.PopupEntity(Loc.GetString("soyuz-assembly-overload"), ent, user);
            return;
        }

        var quality = result.Quality;

        if (quality == SoyuzCyberwareQuality.None)
        {
            _popup.PopupEntity(Loc.GetString("soyuz-assembly-no-core"), ent, user);
            return;
        }

        var blank = ent.Comp.Stock.Keys.FirstOrDefault(id =>
            ent.Comp.Stock[id] > 0
            && _proto.TryIndex<EntityPrototype>(id, out var proto)
            && proto.TryGetComponent<SoyuzCyberwareBlankComponent>(out _, EntityManager.ComponentFactory));

        if (blank == default || needed.Any(pair => ent.Comp.Stock.GetValueOrDefault(pair.Key) < pair.Value))
        {
            _popup.PopupEntity(Loc.GetString("soyuz-assembly-no-parts"), ent, user);
            return;
        }

        if (fromScheme && quality == SoyuzCyberwareQuality.Mark)
            quality = SoyuzCyberwareQuality.Gost;

        var implant = Spawn(board.Implant, Transform(ent).Coordinates);

        if (!TryComp<SoyuzCyberwareImplantComponent>(implant, out var imp))
        {
            Log.Error($"Cyberware blueprint: {board.Implant} is not an implant");
            Del(implant);
            return;
        }

        foreach (var (id, count) in needed)
        {
            ent.Comp.Stock[id] -= count;
        }

        ent.Comp.Stock[blank]--;
        board.Draft.Clear();

        imp.Quality = SoyuzCyberwareBoard.SoyuzStrength(quality);
        var qualityName = Loc.GetString($"soyuz-assembly-quality-{quality.ToString().ToLowerInvariant()}");
        SoyuzApplyModules(imp, result.Modules);
        var labels = new List<string> { qualityName };

        foreach (var module in result.Modules)
        {
            labels.Add(Loc.GetString($"soyuz-assembly-module-{module.ToString().ToLowerInvariant()}"));
        }

        _meta.SetEntityName(implant, $"{Name(implant)} [{string.Join(", ", labels.ToArray())}]");

        if (!fromScheme)
            SoyuzSaveScheme(board, placements);

        _audio.PlayPvs(SoyuzSolderSound, ent);
        _popup.PopupEntity(Loc.GetString("soyuz-assembly-done", ("quality", qualityName)), ent, user);
        _hands.PickupOrDrop(user, implant);
        SoyuzUpdateUi(ent);
    }

    private void SoyuzApplyModules(SoyuzCyberwareImplantComponent imp, HashSet<SoyuzCyberwareModule> modules)
    {
        if (modules.Contains(SoyuzCyberwareModule.Gentle))
            imp.HumanityCost *= 0.75f;

        if (modules.Contains(SoyuzCyberwareModule.Overclock))
        {
            imp.Quality += 0.2f;
            imp.HumanityCost *= 1.3f;
        }

        if (modules.Contains(SoyuzCyberwareModule.Safety) && imp.RemovalMode == SoyuzCyberwareRemovalMode.Fragile)
            imp.RemovalMode = SoyuzCyberwareRemovalMode.Safe;
    }

    /// <summary>Запоминает последнюю удачную схему, эталонные чипы заменяет обычными.</summary>
    private void SoyuzSaveScheme(SoyuzCyberwareBlueprintComponent board, List<SoyuzCyberwarePlacement> placements)
    {
        board.Scheme.Clear();

        foreach (var placement in placements)
        {
            var id = placement.Chip;

            if (_proto.Index<EntityPrototype>(id).TryGetComponent<SoyuzCyberwareChipComponent>(out var chip, EntityManager.ComponentFactory)
                && chip.SchemeReplacement is { } replacement)
                id = replacement;

            board.Scheme.Add(new SoyuzCyberwarePlacement(id, placement.Position, placement.Rotation));
        }
    }

    private Entity<SoyuzCyberwareBlueprintComponent>? SoyuzGetBlueprint(EntityUid table)
    {
        if (!_container.TryGetContainer(table, SoyuzCyberwareAssemblyTableComponent.BlueprintContainerId, out var container))
            return null;

        foreach (var item in container.ContainedEntities)
        {
            if (TryComp<SoyuzCyberwareBlueprintComponent>(item, out var comp))
                return (item, comp);
        }

        return null;
    }

    private void SoyuzOnEjectBlueprint(EntityUid uid, SoyuzCyberwareAssemblyTableComponent comp, SoyuzCyberwareEjectBlueprintMessage msg)
    {
        if (SoyuzGetBlueprint(uid) is not { } blueprint
            || !_container.TryGetContainer(uid, SoyuzCyberwareAssemblyTableComponent.BlueprintContainerId, out var container)
            || !_container.Remove(blueprint.Owner, container))
            return;

        _hands.PickupOrDrop(msg.Actor, blueprint.Owner);
        SoyuzUpdateUi((uid, comp));
    }

    private void SoyuzOnEjectParts(EntityUid uid, SoyuzCyberwareAssemblyTableComponent comp, SoyuzCyberwareEjectPartsMessage msg)
    {
        SoyuzDropParts((uid, comp));
        SoyuzUpdateUi((uid, comp));
    }

    private void SoyuzOnDeconstructed(Entity<SoyuzCyberwareAssemblyTableComponent> ent, ref MachineDeconstructedEvent args)
    {
        SoyuzDropAll(ent);
    }

    private void SoyuzOnDestroyed(Entity<SoyuzCyberwareAssemblyTableComponent> ent, ref DestructionEventArgs args)
    {
        SoyuzDropAll(ent);
    }

    private void SoyuzDropAll(Entity<SoyuzCyberwareAssemblyTableComponent> ent)
    {
        SoyuzDropParts(ent);

        if (_container.TryGetContainer(ent, SoyuzCyberwareAssemblyTableComponent.BlueprintContainerId, out var container))
            _container.EmptyContainer(container);
    }

    private void SoyuzDropParts(Entity<SoyuzCyberwareAssemblyTableComponent> ent)
    {
        var coordinates = Transform(ent).Coordinates;

        foreach (var (id, count) in ent.Comp.Stock)
        {
            for (var i = 0; i < count; i++)
            {
                Spawn(id, coordinates);
            }
        }

        ent.Comp.Stock.Clear();
    }

    private void SoyuzUpdateUi(Entity<SoyuzCyberwareAssemblyTableComponent> ent)
    {
        var board = SoyuzGetBlueprint(ent)?.Comp;
        _ui.SetUiState(ent.Owner, SoyuzCyberwareAssemblyUiKey.Key, new SoyuzCyberwareAssemblyState(
            new Dictionary<EntProtoId, int>(ent.Comp.Stock),
            board?.Implant,
            board?.Width ?? 0,
            board?.Height ?? 0,
            board?.Target ?? 0,
            board?.Power ?? 0,
            board == null ? new() : new(board.Burnt),
            board == null ? new() : new(board.Gold),
            board == null ? new() : new(board.HotCells),
            board == null ? new() : new(board.Scheme),
            board == null ? new() : new(board.Draft)));
    }
}
