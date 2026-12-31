// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using Content.Client.UserInterface.Fragments;
using Content.Shared.CartridgeLoader;
using Content.Shared.DeadSpace._Soyuz.CartridgeLoader;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.DeadSpace._Soyuz.CartridgeLoader;

public sealed partial class GasAnalyzerCartridgeUi : UIFragment
{
    private GasAnalyzerPanel? _panel;

    public override Control GetUIFragmentRoot() => _panel!;

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        if (_panel == null || _panel.Disposed)
            _panel = new GasAnalyzerPanel();

        _panel.Send = () => userInterface.SendMessage(new CartridgeUiMessage(new ScanAtmosphereMessage()));
    }

    public override void UpdateState(BoundUserInterfaceState state) { }
}

public sealed partial class TRayScannerCartridgeUi : UIFragment
{
    private TRayScannerPanel? _panel;

    public override Control GetUIFragmentRoot() => _panel!;

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        if (_panel == null || _panel.Disposed)
            _panel = new TRayScannerPanel();

        _panel.Send = () => userInterface.SendMessage(new CartridgeUiMessage(new ToggleTRayScannerMessage()));
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is TRayScannerCartridgeState scanner && _panel != null)
            _panel.ActionButton.Text = Loc.GetString(scanner.Enabled
                ? "tray-scanner-cartridge-disable"
                : "tray-scanner-cartridge-enable");
    }
}

// The PDA distinguishes consecutive programs by the type of the root control.
public sealed partial class GasAnalyzerPanel() : EngineeringScannerPanel("gas-analyzer-cartridge-scan", "gas-analyzer-cartridge-hint");
public sealed partial class TRayScannerPanel() : EngineeringScannerPanel("tray-scanner-cartridge-enable", "tray-scanner-cartridge-hint");

public abstract partial class EngineeringScannerPanel : BoxContainer
{
    public readonly Button ActionButton = new();
    public Action? Send;

    protected EngineeringScannerPanel(string action, string help)
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 8;
        Margin = new Thickness(8);
        ActionButton.Text = Loc.GetString(action);
        ActionButton.OnPressed += _ => Send?.Invoke();
        AddChild(ActionButton);
        var hint = new RichTextLabel();
        hint.SetMessage(Loc.GetString(help));
        AddChild(hint);
    }
}
