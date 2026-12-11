// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Robust.Client.UserInterface;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

public sealed class CyberwareCapsuleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CyberwareCapsuleWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<CyberwareCapsuleWindow>();
        _window.InstallPressed += implant => SendMessage(new CyberwareInstallMessage(implant));
        _window.RemovePressed += implant => SendMessage(new CyberwareRemoveMessage(implant));
        _window.EjectPressed += implant => SendMessage(new CyberwareEjectMessage(implant));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is CyberwareCapsuleBuiState capsuleState)
            _window?.UpdateState(capsuleState);
    }
}
