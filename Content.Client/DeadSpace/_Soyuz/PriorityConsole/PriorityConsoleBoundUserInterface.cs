// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Linq;
using System.Numerics;
using Content.Client.LateJoin;
using Content.Shared.DeadSpace._Soyuz.PriorityConsole;
using Content.Shared.Roles;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client.DeadSpace._Soyuz.PriorityConsole;

internal static class PriorityBadge
{
    public static readonly Color Gold = Color.FromHex("#FFD353");

    public static TextureRect Create() => new()
    {
        Texture = IoCManager.Resolve<IResourceCache>().GetResource<TextureResource>(
            new ResPath("/Textures/_DeadSpace/_Soyuz/Interface/JobPriority/priority.png")).Texture,
        MinSize = new Vector2(16, 16),
        MaxSize = new Vector2(16, 16),
        Stretch = TextureRect.StretchMode.KeepCentered,
        VerticalAlignment = Control.VAlignment.Center,
        ToolTip = Loc.GetString("priority-console-badge"),
        Visible = false,
    };
}

public sealed class PriorityConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private PriorityConsoleWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<PriorityConsoleWindow>();
        _window.SelectJob += message => SendMessage(message);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is PriorityConsoleState data)
            _window?.Display(data);
    }
}

public sealed class PriorityConsoleWindow : DefaultWindow
{
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly SpriteSystem _sprites = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<SpriteSystem>();
    private readonly Label _current = new() { HorizontalExpand = true, ClipText = true };
    private readonly Button _clear = new() { Text = Loc.GetString("priority-console-clear"), Disabled = true };
    private readonly LineEdit _search = new() { PlaceHolder = Loc.GetString("priority-console-search") };
    private readonly BoxContainer _jobs = new() { Orientation = LayoutOrientation.Vertical, SeparationOverride = 1 };
    private readonly TextureRect _badge = PriorityBadge.Create();
    private PriorityConsoleState? _state;
    public event Action<SetRecommendedJobMessage>? SelectJob;

    public PriorityConsoleWindow()
    {
        Title = Loc.GetString("priority-console-title");
        MinSize = SetSize = new Vector2(440, 510);
        var body = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Margin = new Thickness(12),
        };
        ContentsContainer.AddChild(body);
        body.AddChild(new Label { Text = Loc.GetString("priority-console-current"), FontColorOverride = PriorityBadge.Gold });
        body.AddChild(new BoxContainer
        {
            SeparationOverride = 8,
            Children = { _badge, _current, _clear },
        });
        body.AddChild(_search);
        body.AddChild(new BoxContainer
        {
            Children =
            {
                new Label { Text = Loc.GetString("priority-console-vacancies"), HorizontalExpand = true },
                new Label { Text = Loc.GetString("priority-console-slots") },
            },
        });
        body.AddChild(new ScrollContainer { VerticalExpand = true, Children = { _jobs } });
        _search.OnTextChanged += _ => RefreshList();
        _clear.OnPressed += _ =>
        {
            if (_state is { Selected.Count: > 0 } state)
                SelectJob?.Invoke(new SetRecommendedJobMessage(state.Station, null, false));
        };
        _current.Text = Loc.GetString("priority-console-none");
    }

    public void Display(PriorityConsoleState state)
    {
        _state = state;
        var names = state.Selected.Select(id => _prototypes.Index(id).LocalizedName).OrderBy(name => name).ToArray();
        _clear.Disabled = names.Length == 0;
        _badge.Visible = names.Length > 0;
        _current.Text = names.Length switch
        {
            0 => Loc.GetString("priority-console-none"),
            1 => names[0],
            _ => Loc.GetString("priority-console-selected", ("count", names.Length)),
        };
        _current.ToolTip = string.Join("\n", names);
        RefreshList();
    }

    private void RefreshList()
    {
        if (_state is not { } state)
            return;

        _jobs.RemoveAllChildren();
        var filter = _search.Text.Trim();
        var shown = new HashSet<ProtoId<JobPrototype>>();
        var departments = _prototypes.EnumeratePrototypes<DepartmentPrototype>().ToArray();
        Array.Sort(departments, DepartmentUIComparer.Instance);
        foreach (var department in departments)
        {
            var title = Loc.GetString(department.Name);
            var match = title.Contains(filter, StringComparison.CurrentCultureIgnoreCase);
            var index = 0;
            foreach (var id in department.Roles)
            {
                if (!state.Jobs.TryGetValue(id, out var slots) || shown.Contains(id))
                    continue;

                var job = _prototypes.Index(id);
                if (!match && !job.LocalizedName.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
                    continue;

                shown.Add(id);
                if (index == 0)
                {
                    _jobs.AddChild(new Label
                    {
                        Text = title,
                        FontColorOverride = department.Color,
                        Margin = new Thickness(4, 6, 0, 3),
                    });
                }

                var selected = state.Selected.Contains(id);
                var button = new ContainerButton { HorizontalExpand = true, ToolTip = job.LocalizedName };
                button.AddStyleClass(LateJoinGui.GetJobRowStyleClass(index++));
                var row = new BoxContainer { SeparationOverride = 8, HorizontalExpand = true };
                row.AddChild(LateJoinGui.CreateJobIcon(_sprites.Frame0(_prototypes.Index(job.Icon).Icon)));
                row.AddChild(new Label
                {
                    Text = job.LocalizedName,
                    ClipText = true,
                    HorizontalExpand = true,
                    FontColorOverride = selected ? PriorityBadge.Gold : null,
                });
                var badge = PriorityBadge.Create();
                badge.Visible = selected;
                row.AddChild(new Control { MinSize = new Vector2(16, 16), Children = { badge } });

                row.AddChild(new Label
                {
                    Text = slots?.ToString() ?? "∞",
                    MinWidth = 36,
                    Align = Label.AlignMode.Right,
                });
                button.AddChild(row);
                button.OnPressed += _ => SelectJob?.Invoke(new SetRecommendedJobMessage(state.Station, id, !selected));
                _jobs.AddChild(button);
            }
        }

        if (shown.Count == 0)
            _jobs.AddChild(new Label { Text = Loc.GetString(filter.Length == 0 ? "priority-console-empty" : "priority-console-no-results") });
    }
}
