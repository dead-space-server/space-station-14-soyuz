// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Redspace;

namespace Content.Client.DeadSpace._Soyuz.Redspace.Core;

public sealed class RedspaceCoreBoundUserInterface : BoundUserInterface
{
    private RedspaceCoreWindow? _window;

    public RedspaceCoreBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = new RedspaceCoreWindow();
        _window.OnClose += Close;
        _window.OnDischarge += () => SendMessage(new RedspaceCoreDischargeMessage());
        _window.OpenCentered();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is RedspaceCoreUiState coreState)
            _window?.UpdateState(coreState);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
            _window?.Dispose();
    }
}
