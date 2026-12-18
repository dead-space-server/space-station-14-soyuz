// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Content.Shared.DeadSpace._Soyuz.NuclearReactor;
using Robust.Client.GameObjects;

namespace Content.Client.DeadSpace._Soyuz.NuclearReactor;

/// <summary>
/// Общий интерфейс реактора, парогенератора, турбины и конденсатора.
/// </summary>
public sealed class ReactorDeviceBoundUserInterface : BoundUserInterface
{
    private ReactorDeviceWindow? _window;

    public ReactorDeviceBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = new ReactorDeviceWindow();
        _window.OnClose += Close;
        _window.ControlChanged += (id, value) => SendMessage(new ReactorDeviceControlMessage(id, value));
        _window.OpenCentered();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is ReactorDeviceBuiState reactorState)
            _window?.Update(reactorState);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
            _window?.Dispose();
    }
}
