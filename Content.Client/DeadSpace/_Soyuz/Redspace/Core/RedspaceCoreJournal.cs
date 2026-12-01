// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Redspace;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Redspace.Core;

/// <summary>
/// Scrolling terminal log of the core: newest entries on top, typed in character by character.
/// </summary>
public sealed class RedspaceCoreJournal : ScrollContainer
{
    private const int MaxLines = 60;
    private const float TypeSpeed = 55f;

    [Dependency] private readonly IResourceCache _cache = default!;
    [Dependency] private readonly ILocalizationManager _loc = default!;

    private readonly BoxContainer _lines = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 2,
    };

    private readonly Label _empty = new();
    private readonly HashSet<long> _seen = new();
    private readonly List<TypingLine> _typing = new();
    private readonly Font _font;

    private bool _initialized;
    private float _blink;

    private sealed class TypingLine
    {
        public Label Label = default!;
        public string Text = string.Empty;
        public float Shown;
    }

    public RedspaceCoreJournal()
    {
        IoCManager.InjectDependencies(this);

        _font = new VectorFont(_cache.GetResource<FontResource>("/Fonts/NotoSansMono/NotoSansMono-Regular.ttf"), 11);
        HScrollEnabled = false;
        MinSize = new System.Numerics.Vector2(320, 120);

        _empty.Text = Loc.GetString("redspace-core-journal-empty");
        _empty.FontOverride = _font;
        _empty.FontColorOverride = RedspaceCoreColors.Grid;

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        root.AddChild(_empty);
        root.AddChild(_lines);
        AddChild(root);
    }

    public void Update(IReadOnlyList<RedspaceCoreMarker> markers)
    {
        foreach (var marker in markers)
        {
            if (_seen.Add(marker.Id))
                AddLine(marker, _initialized);
        }

        _initialized = true;

        while (_lines.ChildCount > MaxLines)
        {
            _lines.RemoveChild(_lines.GetChild(_lines.ChildCount - 1));
        }

        _empty.Visible = _lines.ChildCount == 0;
    }

    private void AddLine(RedspaceCoreMarker marker, bool animate)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0f, marker.RoundSeconds));
        var detail = marker.Detail == null ? string.Empty : RedspaceLoc.Resolve(_loc, marker.Detail);
        var text = $"[{(int) time.TotalMinutes:00}:{time.Seconds:00}] {RedspaceLoc.Resolve(_loc, marker.Text, ("detail", detail))}";

        var label = new Label
        {
            FontOverride = _font,
            FontColorOverride = RedspaceCoreColors.ForMarker(marker.Kind),
            Text = animate ? string.Empty : text,
        };

        _lines.AddChild(label);
        label.SetPositionFirst();

        if (animate)
            _typing.Add(new TypingLine { Label = label, Text = text });
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _blink += args.DeltaSeconds;

        for (var i = _typing.Count - 1; i >= 0; i--)
        {
            var line = _typing[i];
            line.Shown += args.DeltaSeconds * TypeSpeed;
            var count = Math.Min(line.Text.Length, (int) line.Shown);

            if (count >= line.Text.Length)
            {
                line.Label.Text = line.Text;
                _typing.RemoveAt(i);
                continue;
            }

            line.Label.Text = line.Text[..count] + (_blink % 0.6f < 0.3f ? "▌" : " ");
        }
    }
}
