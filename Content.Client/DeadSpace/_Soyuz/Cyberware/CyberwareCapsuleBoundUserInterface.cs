// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Robust.Client.UserInterface;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

public sealed class SoyuzCyberwareCapsuleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SoyuzCyberwareCapsuleWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<SoyuzCyberwareCapsuleWindow>();
        _window.InstallPressed += implant => SendMessage(new SoyuzCyberwareInstallMessage(implant));
        _window.RemovePressed += implant => SendMessage(new SoyuzCyberwareRemoveMessage(implant));
        _window.EjectPressed += implant => SendMessage(new SoyuzCyberwareEjectMessage(implant));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is SoyuzCyberwareCapsuleBuiState capsuleState)
            _window?.UpdateState(capsuleState);
    }
}
