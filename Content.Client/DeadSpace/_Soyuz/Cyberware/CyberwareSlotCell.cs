// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

public enum SoyuzCyberwareCellState : byte
{
    Empty,
    Filled,
    Selected,
    Locked
}

/// <summary>Ячейка слота в окне капсулы: фиксированный размер, угловые скобки, полоса класса импланта, плюс у пустой и штриховка у закрытой.</summary>
public sealed class SoyuzCyberwareSlotCell : Control
{
    public const float CellWidth = 88f;
    public const float CellHeight = 60f;

    private static readonly Color Border = Color.FromHex("#f0a030");
    private static readonly Color BorderHover = Color.FromHex("#ffd36a");
    private static readonly Color BorderLocked = Color.FromHex("#4a4038");
    private static readonly Color BorderEmpty = Color.FromHex("#7a4a1c");

    private readonly Label _label = new()
    {
        Align = Label.AlignMode.Center,
        VAlign = Label.VAlignMode.Center,
        MouseFilter = MouseFilterMode.Ignore
    };

    private readonly int _perLine;
    private readonly float _k;
    private SoyuzCyberwareCellState _state;
    private bool _hover;
    private bool _highlight;
    private Color _accent = Border;

    public event Action? Pressed;

    public SoyuzCyberwareSlotCell(float scale = 1f)
    {
        _k = scale;
        MinSize = new Vector2(CellWidth * scale, CellHeight * scale);
        MaxSize = new Vector2(CellWidth * scale, CellHeight * scale);
        MouseFilter = MouseFilterMode.Stop;

        var fontSize = SoyuzCyberwareText.SoyuzFontSize(10f, scale);
        _perLine = Math.Clamp((int) (CellWidth * scale / (fontSize * 0.64f)), 7, 18);

        if (SoyuzCyberwareText.SoyuzFont(fontSize) is { } font)
            _label.FontOverride = font;

        AddChild(_label);
        Apply();

        OnKeyBindDown += args =>
        {
            if (_state == SoyuzCyberwareCellState.Locked || args.Function != EngineKeyFunctions.UIClick)
                return;

            args.Handle();
            Pressed?.Invoke();
        };

        OnMouseEntered += _ =>
        {
            _hover = true;
            Apply();
        };

        OnMouseExited += _ =>
        {
            _hover = false;
            Apply();
        };
    }

    /// <summary>Подсветка пустой ячейки, подходящей под выбранный в хранилище имплант.</summary>
    public bool Highlight
    {
        get => _highlight;
        set
        {
            _highlight = value;
            Apply();
        }
    }

    public void Set(SoyuzCyberwareCellState state, string text, Color? accent = null)
    {
        _state = state;
        _accent = accent ?? Border;
        _label.Text = SoyuzCyberwareText.SoyuzWrap(text, _perLine, 3);
        Apply();
    }

    private void Apply()
    {
        _label.FontColorOverride = _state == SoyuzCyberwareCellState.Locked
            ? Color.FromHex("#6a5f55")
            : Color.FromHex("#ffe29a");
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var w = (float) PixelSize.X;
        var h = (float) PixelSize.Y;
        var box = new UIBox2(Vector2.Zero, new Vector2(w, h));

        var background = _state switch
        {
            SoyuzCyberwareCellState.Filled => Color.FromHex("#2a1d0b"),
            SoyuzCyberwareCellState.Selected => Color.FromHex("#5a3f0e"),
            SoyuzCyberwareCellState.Locked => Color.FromHex("#14100e"),
            _ => _highlight ? Color.FromHex("#2b1c08") : Color.FromHex("#150e0b")
        };

        handle.DrawRect(box, background);

        var border = _state switch
        {
            SoyuzCyberwareCellState.Locked => BorderLocked,
            SoyuzCyberwareCellState.Empty => _highlight ? BorderHover : _hover ? Border : BorderEmpty,
            _ => _hover ? BorderHover : _accent
        };

        if (_state == SoyuzCyberwareCellState.Locked)
            DrawHatch(handle, w, h, _k);

        if (_state == SoyuzCyberwareCellState.Empty)
            DrawPlus(handle, w, h, _k, _highlight ? BorderHover : BorderEmpty);

        handle.DrawRect(box, border, false);

        if (_state == SoyuzCyberwareCellState.Selected)
            handle.DrawRect(new UIBox2(new Vector2(2f * _k, 2f * _k), new Vector2(w - 2f * _k, h - 2f * _k)), border, false);

        if (_state is SoyuzCyberwareCellState.Filled or SoyuzCyberwareCellState.Selected)
            handle.DrawRect(new UIBox2(new Vector2(0f, h - 4f * _k), new Vector2(w, h)), _accent);

        if (_state != SoyuzCyberwareCellState.Locked)
            DrawCorners(handle, w, h, _k, _hover || _highlight || _state == SoyuzCyberwareCellState.Selected ? BorderHover : border);
    }

    private static void DrawCorners(DrawingHandleScreen handle, float w, float h, float k, Color color)
    {
        var length = 9f * k;
        var thick = MathF.Max(1f, MathF.Round(2f * k));

        handle.DrawRect(new UIBox2(new Vector2(0f, 0f), new Vector2(length, thick)), color);
        handle.DrawRect(new UIBox2(new Vector2(0f, 0f), new Vector2(thick, length)), color);
        handle.DrawRect(new UIBox2(new Vector2(w - length, 0f), new Vector2(w, thick)), color);
        handle.DrawRect(new UIBox2(new Vector2(w - thick, 0f), new Vector2(w, length)), color);
        handle.DrawRect(new UIBox2(new Vector2(0f, h - thick), new Vector2(length, h)), color);
        handle.DrawRect(new UIBox2(new Vector2(0f, h - length), new Vector2(thick, h)), color);
        handle.DrawRect(new UIBox2(new Vector2(w - length, h - thick), new Vector2(w, h)), color);
        handle.DrawRect(new UIBox2(new Vector2(w - thick, h - length), new Vector2(w, h)), color);
    }

    private static void DrawPlus(DrawingHandleScreen handle, float w, float h, float k, Color color)
    {
        var cx = w / 2f;
        var cy = h / 2f;
        var arm = 7f * k;
        var half = MathF.Max(0.5f, k);
        handle.DrawRect(new UIBox2(new Vector2(cx - arm, cy - half), new Vector2(cx + arm, cy + half)), color);
        handle.DrawRect(new UIBox2(new Vector2(cx - half, cy - arm), new Vector2(cx + half, cy + arm)), color);
    }

    private static void DrawHatch(DrawingHandleScreen handle, float w, float h, float k)
    {
        var color = new Color(0.45f, 0.33f, 0.22f, 0.22f);

        for (var x = -h; x < w; x += 10f * k)
        {
            var from = new Vector2(x, h);
            var to = new Vector2(x + h, 0f);

            if (from.X < 0f)
                from = new Vector2(0f, h + x);

            if (to.X > w)
                to = new Vector2(w, h - (w - x));

            handle.DrawLine(from, to, color);
        }
    }
}
