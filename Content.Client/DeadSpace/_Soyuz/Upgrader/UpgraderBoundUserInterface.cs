// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using Content.Shared.DeadSpace._Soyuz.Upgrader;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.Client.DeadSpace._Soyuz.Upgrader;

public sealed class UpgraderBoundUserInterface : BoundUserInterface
{
    private UpgraderWindow? _window;

    public UpgraderBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = new UpgraderWindow();
        _window.OnClose += Close;
        _window.MultiplierSelected += i => SendMessage(new UpgraderSelectMultiplierMessage(i));
        _window.TargetSelected += p => SendMessage(new UpgraderSelectTargetMessage(p));
        _window.StartPressed += () => SendMessage(new UpgraderStartMessage());
        _window.EjectPressed += () => SendMessage(new UpgraderEjectMessage());
        _window.OpenCentered();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is UpgraderBoundUserInterfaceState s)
            _window?.Update(s);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
            _window?.Dispose();
    }
}
