// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using Content.Shared.DeadSpace._Soyuz.Telecommunications;
using Robust.Client.UserInterface;

namespace Content.Client.DeadSpace._Soyuz.Telecommunications;

public sealed class TelecommunicationBlacklistConsoleBoundUserInterface(EntityUid owner, Enum uiKey)
    : BoundUserInterface(owner, uiKey)
{
    private TelecommunicationBlacklistConsoleWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<TelecommunicationBlacklistConsoleWindow>();
        _window.OnTargetSelected += target =>
            SendMessage(new SelectTelecommunicationBlacklistTargetMessage(target));
        _window.OnApply += (target, channels) =>
            SendMessage(new ApplyTelecommunicationBlacklistMessage(target, channels));
        _window.OnRefresh += () =>
            SendMessage(new RefreshTelecommunicationBlacklistConsoleMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is TelecommunicationBlacklistConsoleState consoleState)
            _window?.UpdateState(consoleState);
    }
}
