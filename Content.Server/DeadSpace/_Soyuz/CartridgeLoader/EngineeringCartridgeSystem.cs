// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Linq;
using Content.Server.CartridgeLoader;
using Content.Server.SubFloor;
using Content.Shared.Atmos.Components;
using Content.Shared.CartridgeLoader;
using Content.Shared.DeadSpace._Soyuz.CartridgeLoader;
using Content.Shared.Inventory;
using Content.Shared.SubFloor;
using Robust.Server.GameObjects;
using static Content.Shared.Atmos.Components.GasAnalyzerComponent;

namespace Content.Server.DeadSpace._Soyuz.CartridgeLoader;

[RegisterComponent]
public sealed partial class GasAnalyzerCartridgeComponent : Component;

[RegisterComponent]
public sealed partial class TRayScannerCartridgeComponent : Component;

public sealed partial class EngineeringCartridgeSystem : EntitySystem
{
    [Dependency] private readonly CartridgeLoaderSystem _loader = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly TrayScannerSystem _scanner = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<GasAnalyzerCartridgeComponent, CartridgeAddedEvent>(OnGasAdded);
        SubscribeLocalEvent<GasAnalyzerCartridgeComponent, CartridgeRemovedEvent>(OnGasRemoved);
        SubscribeLocalEvent<GasAnalyzerCartridgeComponent, CartridgeMessageEvent>(OnGasMessage);
        SubscribeLocalEvent<TRayScannerCartridgeComponent, CartridgeUiReadyEvent>(OnScannerReady);
        SubscribeLocalEvent<TRayScannerCartridgeComponent, CartridgeMessageEvent>(OnScannerMessage);
        SubscribeLocalEvent<TRayScannerCartridgeComponent, CartridgeRemovedEvent>(OnScannerRemoved);
    }

    private void OnGasAdded(EntityUid uid, GasAnalyzerCartridgeComponent comp, CartridgeAddedEvent args)
    {
        if (_ui.HasUi(args.Loader, GasAnalyzerUiKey.Key))
            EnsureComp<GasAnalyzerComponent>(args.Loader);
    }

    private void OnGasRemoved(EntityUid uid, GasAnalyzerCartridgeComponent comp, CartridgeRemovedEvent args)
    {
        if (TerminatingOrDeleted(args.Loader) || !HasComp<GasAnalyzerComponent>(args.Loader) ||
            _loader.HasProgram<GasAnalyzerCartridgeComponent>(args.Loader))
            return;

        _ui.CloseUi(args.Loader, GasAnalyzerUiKey.Key);
        RemComp<GasAnalyzerComponent>(args.Loader);
    }

    private void OnGasMessage(EntityUid uid, GasAnalyzerCartridgeComponent comp, CartridgeMessageEvent args)
    {
        if (args is ScanAtmosphereMessage && TryGetActiveLoader(uid, args, out var pda) &&
            HasComp<GasAnalyzerComponent>(pda))
            _ui.TryOpenUi(pda, GasAnalyzerUiKey.Key, args.Actor);
    }

    private bool TryGetActiveLoader(EntityUid uid, CartridgeMessageEvent args, out EntityUid pda)
    {
        pda = GetEntity(args.LoaderUid);
        return TryComp<CartridgeComponent>(uid, out var cartridge) && cartridge.LoaderUid == pda &&
               TryComp<CartridgeLoaderComponent>(pda, out var loader) && loader.ActiveProgram == uid;
    }

    private void OnScannerReady(EntityUid uid, TRayScannerCartridgeComponent comp, CartridgeUiReadyEvent args)
    {
        UpdateScannerUi(args.Loader);
    }

    private void OnScannerMessage(EntityUid uid, TRayScannerCartridgeComponent comp, CartridgeMessageEvent args)
    {
        if (args is not ToggleTRayScannerMessage || !TryGetActiveLoader(uid, args, out var pda))
            return;

        SetScanner(pda, !HasComp<TrayScannerComponent>(pda));
        UpdateScannerUi(pda);
    }

    private void UpdateScannerUi(EntityUid pda)
    {
        _loader.UpdateCartridgeUiState(pda, new TRayScannerCartridgeState(HasComp<TrayScannerComponent>(pda)));
    }

    private void OnScannerRemoved(EntityUid uid, TRayScannerCartridgeComponent comp, CartridgeRemovedEvent args)
    {
        if (!TerminatingOrDeleted(args.Loader) && HasComp<TrayScannerComponent>(args.Loader) &&
            !_loader.HasProgram<TRayScannerCartridgeComponent>(args.Loader))
            SetScanner(args.Loader, false);
    }

    private void SetScanner(EntityUid pda, bool enabled)
    {
        // Adding a scanner to a PDA already in a slot does not raise an equip event.
        var parent = Transform(pda).ParentUid;
        var equipped = parent.IsValid() && _inventory.GetHandOrInventoryEntities(parent).Contains(pda);
        _scanner.SetCartridgeScanner(pda, equipped ? parent : null, enabled);
    }
}
