// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Robust.Client.UserInterface;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

public sealed class SoyuzCyberwareAssemblyBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SoyuzCyberwareAssemblyWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<SoyuzCyberwareAssemblyWindow>();
        _window.SolderPressed += placements => SendMessage(new SoyuzCyberwareSolderMessage(placements));
        _window.DraftChanged += placements => SendMessage(new SoyuzCyberwareDraftMessage(placements));
        _window.RepeatPressed += () => SendMessage(new SoyuzCyberwareRepeatSchemeMessage());
        _window.EjectBlueprintPressed += () => SendMessage(new SoyuzCyberwareEjectBlueprintMessage());
        _window.EjectPartsPressed += () => SendMessage(new SoyuzCyberwareEjectPartsMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is SoyuzCyberwareAssemblyState assembly)
            _window?.SoyuzUpdateState(assembly);
    }
}
