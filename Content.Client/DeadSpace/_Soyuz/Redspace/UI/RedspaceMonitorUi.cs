// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Client.UserInterface.Fragments;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Client.UserInterface;

namespace Content.Client.DeadSpace._Soyuz.Redspace.UI;

/// <summary>
/// UI fragment of the redspace monitor PDA program.
/// </summary>
public sealed partial class RedspaceMonitorUi : UIFragment
{
    private RedspaceMonitorFragment? _fragment;

    public override Control GetUIFragmentRoot()
    {
        return _fragment!;
    }

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        _fragment = new RedspaceMonitorFragment();
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is RedspaceMonitorUiState monitorState)
            _fragment?.UpdateState(monitorState);
    }
}
