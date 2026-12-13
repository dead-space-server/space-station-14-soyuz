// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using Content.Shared.DeadSpace._Soyuz.Fusion;

namespace Content.Client.DeadSpace._Soyuz.Fusion;

public sealed class FusionBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private FusionWindow? _window;

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not FusionUiState data)
            return;

        if (_window == null)
        {
            _window = data.Separator
                ? new SeparatorWindow(msg => SendMessage(msg))
                : new ReactorWindow(msg => SendMessage(msg));
            _window.OnClose += Close;
            _window.OpenCentered();
        }

        _window.Display(data, EntMan.GetComponent<TransformComponent>(Owner).LocalRotation);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _window != null)
        {
            _window.OnClose -= Close;
            _window.Close();
        }
        base.Dispose(disposing);
    }
}
