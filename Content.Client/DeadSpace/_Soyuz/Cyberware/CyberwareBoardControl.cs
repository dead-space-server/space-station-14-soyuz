// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

public readonly record struct SoyuzCyberwareBoardShape(
    SoyuzCyberwareChipKind Kind,
    List<Vector2i> Cells,
    List<Vector2i> Pins,
    Color Color,
    bool Powered,
    bool Hot,
    bool Jammed);

/// <summary>Плата: размер клетки подстраивается под размер окна.</summary>
public sealed class SoyuzCyberwareBoardControl : Control
{
    public event Action<Vector2i>? CellClicked;
    public event Action? RotatePressed;

    /// <summary>Можно ли поставить выбранный чип в эту клетку.</summary>
    public Func<Vector2i, bool>? CanPlace;

    private int _width;
    private int _height;
    private List<Vector2i> _burnt = new();
    private List<Vector2i> _gold = new();
    private List<Vector2i> _hotCells = new();
    private List<SoyuzCyberwareBoardShape> _shapes = new();
    private SoyuzCyberwareBoardShape? _preview;
    private Vector2i? _hover;
    private float _time;
    private float _flash;
    private string _stamp = string.Empty;
    private Color _stampColor;
    private float _stampTime;
    private readonly Font _stampFont = SoyuzCyberwareDraw.SoyuzFont(26, true);
    private readonly List<(Vector2i Cell, Vector2 Direction, float Life)> _sparks = new();

    public SoyuzCyberwareBoardControl()
    {
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
    }

    public void SoyuzSetBoard(
        int width,
        int height,
        List<Vector2i> burnt,
        List<Vector2i> gold,
        List<Vector2i> hotCells,
        List<SoyuzCyberwareBoardShape> shapes,
        SoyuzCyberwareBoardShape? preview)
    {
        _width = width;
        _height = height;
        _burnt = burnt;
        _gold = gold;
        _hotCells = hotCells;
        _shapes = shapes;
        _preview = preview;
    }

    public void SoyuzStamp(string text, Color color)
    {
        _stamp = text;
        _stampColor = color;
        _stampTime = 2.2f;
        _flash = 1f;
    }

    public void SoyuzSpark(List<Vector2i> cells)
    {
        foreach (var cell in cells)
        {
            for (var i = 0; i < 7; i++)
            {
                var angle = Random.Shared.NextSingle() * MathF.Tau;
                var speed = 0.5f + Random.Shared.NextSingle();
                _sparks.Add((cell, new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed, 1f));
            }
        }
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _time += args.DeltaSeconds;
        _flash = MathF.Max(0f, _flash - args.DeltaSeconds * 1.5f);
        _stampTime = MathF.Max(0f, _stampTime - args.DeltaSeconds);

        for (var i = _sparks.Count - 1; i >= 0; i--)
        {
            var (cell, direction, life) = _sparks[i];
            life -= args.DeltaSeconds * 2.2f;

            if (life <= 0f)
                _sparks.RemoveAt(i);
            else
                _sparks[i] = (cell, direction, life);
        }
    }

    // Дополнительная колонка слева занята разъёмом питания.
    private float SoyuzCellSize => MathF.Floor(MathF.Min(
        (PixelSize.X - 24f * UIScale) / (_width + 1),
        (PixelSize.Y - 24f * UIScale) / _height));

    private Vector2 SoyuzOrigin => new(
        (PixelSize.X - SoyuzCellSize * (_width + 1)) / 2f + SoyuzCellSize,
        (PixelSize.Y - SoyuzCellSize * _height) / 2f);

    private UIBox2 SoyuzBox(Vector2i cell)
    {
        var size = SoyuzCellSize;
        var start = SoyuzOrigin + new Vector2(cell.X, cell.Y) * size;
        return new UIBox2(start, start + new Vector2(size, size));
    }

    private Vector2i? SoyuzCellAt(Vector2 position)
    {
        if (_width == 0 || SoyuzCellSize <= 0)
            return null;

        var local = (position - SoyuzOrigin) / SoyuzCellSize;
        var x = (int) MathF.Floor(local.X);
        var y = (int) MathF.Floor(local.Y);
        return x >= 0 && y >= 0 && x < _width && y < _height ? new Vector2i(x, y) : null;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var scale = UIScale;
        var outer = new UIBox2(Vector2.Zero, PixelSize);
        SoyuzCyberwareDraw.SoyuzFrame(handle, outer, 10f * scale, 2f * scale, SoyuzCyberwareDraw.Disc, SoyuzCyberwareDraw.Cavity);

        if (_width == 0 || SoyuzCellSize <= 0)
            return;

        var size = SoyuzCellSize;
        var pulse = 0.5f + 0.5f * MathF.Sin(_time * 6f);

        for (var x = 0; x < _width; x++)
        {
            for (var y = 0; y < _height; y++)
            {
                SoyuzDrawCell(handle, new Vector2i(x, y));
            }
        }

        // Разъём питания.
        var plug = SoyuzBox(new Vector2i(-1, SoyuzCyberwareBoard.SoyuzSource(_height).Y));
        var center = plug.Center;
        handle.DrawRect(new UIBox2(center.X, center.Y - size * 0.08f, plug.Right, center.Y + size * 0.08f), SoyuzCyberwareDraw.Current);
        handle.DrawCircle(center, size * (0.34f + 0.03f * pulse), SoyuzCyberwareDraw.Current);
        handle.DrawCircle(center, size * 0.25f, SoyuzCyberwareDraw.Disc);
        handle.DrawRect(new UIBox2(center.X - size * 0.1f, center.Y - size * 0.12f, center.X - size * 0.03f, center.Y + size * 0.12f), SoyuzCyberwareDraw.Current);
        handle.DrawRect(new UIBox2(center.X + size * 0.03f, center.Y - size * 0.12f, center.X + size * 0.1f, center.Y + size * 0.12f), SoyuzCyberwareDraw.Current);

        foreach (var shape in _shapes)
        {
            SoyuzDrawChip(handle, shape, Vector2i.Zero, 1f);
        }

        if (_preview is { } preview && _hover is { } hover)
        {
            var valid = CanPlace?.Invoke(hover) ?? false;
            SoyuzDrawChip(handle, preview, hover, 0.45f);

            foreach (var cell in preview.Cells)
            {
                handle.DrawRect(SoyuzCyberwareDraw.SoyuzShrink(SoyuzBox(cell + hover), 1f), valid ? SoyuzCyberwareDraw.Good : SoyuzCyberwareDraw.Bad, false);
            }
        }

        foreach (var (cell, direction, life) in _sparks)
        {
            var from = SoyuzBox(cell).Center + direction * size * (1f - life);
            handle.DrawLine(from, from + direction * size * 0.18f * life, SoyuzCyberwareDraw.Current.WithAlpha(life));
            handle.DrawCircle(from, size * 0.04f * life, Color.White.WithAlpha(life));
        }

        if (_flash > 0f)
            SoyuzCyberwareDraw.SoyuzRound(handle, SoyuzCyberwareDraw.SoyuzShrink(outer, 2f * scale), 8f * scale, SoyuzCyberwareDraw.Current.WithAlpha(_flash * 0.25f));

        if (_stampTime <= 0f)
            return;

        var width = SoyuzCyberwareDraw.SoyuzMeasure(_stampFont, _stamp, scale) + 48f * scale;
        var height = _stampFont.GetLineHeight(scale) + 24f * scale;
        var start = (new Vector2(PixelSize.X, PixelSize.Y) - new Vector2(width, height)) / 2f;
        var stamp = new UIBox2(start, start + new Vector2(width, height));
        SoyuzCyberwareDraw.SoyuzFrame(handle, stamp, height / 2f, 4f * scale, _stampColor, SoyuzCyberwareDraw.Back);
        handle.DrawString(_stampFont, start + new Vector2(24f * scale, 12f * scale), _stamp, scale, _stampColor);
    }

    private void SoyuzDrawCell(DrawingHandleScreen handle, Vector2i cell)
    {
        var scale = UIScale;
        var size = SoyuzCellSize;
        var box = SoyuzCyberwareDraw.SoyuzShrink(SoyuzBox(cell), 2f * scale);

        if (_burnt.Contains(cell))
        {
            SoyuzCyberwareDraw.SoyuzRound(handle, box, 5f * scale, Color.Black);
            handle.DrawLine(box.TopLeft, box.BottomRight, SoyuzCyberwareDraw.Bad.WithAlpha(0.7f));
            handle.DrawLine(box.TopRight, box.BottomLeft, SoyuzCyberwareDraw.Bad.WithAlpha(0.7f));
            return;
        }

        var gold = _gold.Contains(cell);
        var hot = _hotCells.Contains(cell);
        var edge = gold ? SoyuzCyberwareDraw.Gold : hot ? Color.OrangeRed : SoyuzCyberwareDraw.Disc;
        SoyuzCyberwareDraw.SoyuzFrame(handle, box, 5f * scale, gold || hot ? 2.5f * scale : scale, edge, SoyuzCyberwareDraw.Back);

        if (gold || hot)
            handle.DrawCircle(box.Center, size * 0.16f, edge.WithAlpha(0.35f));
        else
            handle.DrawCircle(box.Center, size * 0.04f, SoyuzCyberwareDraw.Disc);
    }

    private void SoyuzDrawChip(DrawingHandleScreen handle, SoyuzCyberwareBoardShape shape, Vector2i offset, float alpha)
    {
        var scale = UIScale;
        var size = SoyuzCellSize;
        var pulse = 0.5f + 0.5f * MathF.Sin(_time * 6f);
        var trace = shape.Kind == SoyuzCyberwareChipKind.Conductor;
        var body = (trace ? SoyuzCyberwareDraw.Disc : shape.Color).WithAlpha(alpha);
        var margin = size * 0.1f;
        var middle = Vector2.Zero;

        foreach (var cell in shape.Cells)
        {
            var box = SoyuzCyberwareDraw.SoyuzShrink(SoyuzBox(cell + offset), margin);
            middle += SoyuzBox(cell + offset).Center;
            SoyuzCyberwareDraw.SoyuzRound(handle, box, size * 0.16f, body);

            // Перемычки склеивают клетки в один корпус.
            if (shape.Cells.Contains(cell + new Vector2i(1, 0)))
                handle.DrawRect(new UIBox2(box.Right - size * 0.16f, box.Top, box.Right + margin * 2f + size * 0.16f, box.Bottom), body);

            if (shape.Cells.Contains(cell + new Vector2i(0, 1)))
                handle.DrawRect(new UIBox2(box.Left, box.Bottom - size * 0.16f, box.Right, box.Bottom + margin * 2f + size * 0.16f), body);
        }

        middle /= Math.Max(1, shape.Cells.Count);

        if (trace)
        {
            var copper = (shape.Powered ? SoyuzCyberwareDraw.Current : SoyuzCyberwareDraw.Copper).WithAlpha(alpha);
            var half = new Vector2(size * 0.08f, size * 0.08f);

            for (var i = 0; i < shape.Cells.Count; i++)
            {
                var cell = shape.Cells[i];
                var start = SoyuzBox(cell + offset).Center;

                if (i > 0)
                {
                    var previous = SoyuzBox(shape.Cells[i - 1] + offset).Center;
                    handle.DrawRect(new UIBox2(Vector2.Min(previous, start) - half, Vector2.Max(previous, start) + half), copper);
                }

                foreach (var pin in shape.Pins)
                {
                    if (Math.Abs(cell.X - pin.X) + Math.Abs(cell.Y - pin.Y) != 1 || shape.Cells.Contains(pin))
                        continue;

                    var end = (start + SoyuzBox(pin + offset).Center) / 2f;
                    handle.DrawRect(new UIBox2(Vector2.Min(start, end) - half, Vector2.Max(start, end) + half), copper);

                    // Бегущая искра по запитанной дорожке.
                    if (shape.Powered)
                        handle.DrawCircle(Vector2.Lerp(start, end, _time * 1.6f % 1f), size * 0.07f, Color.White.WithAlpha(alpha));
                }

                handle.DrawCircle(start, size * 0.12f, copper);
            }

            return;
        }

        SoyuzDrawIcon(handle, shape.Kind, middle, size, alpha);

        // Лампочка питания в углу корпуса.
        if (shape.Kind != SoyuzCyberwareChipKind.Radiator && shape.Cells.Count > 0)
        {
            var corner = SoyuzBox(shape.Cells[0] + offset).TopLeft + new Vector2(size * 0.24f, size * 0.24f);
            handle.DrawCircle(corner, size * 0.09f, Color.Black.WithAlpha(alpha));
            handle.DrawCircle(corner, size * 0.065f, (shape.Powered ? SoyuzCyberwareDraw.Good : SoyuzCyberwareDraw.Bad).WithAlpha(alpha));
        }

        if (!shape.Hot && !shape.Jammed)
            return;

        var warning = shape.Jammed ? Color.Magenta : SoyuzCyberwareDraw.Bad;

        foreach (var cell in shape.Cells)
        {
            var box = SoyuzCyberwareDraw.SoyuzShrink(SoyuzBox(cell + offset), margin);
            handle.DrawRect(box, warning.WithAlpha(0.15f + 0.3f * pulse));
            handle.DrawRect(SoyuzCyberwareDraw.SoyuzShrink(box, -2f * scale), warning, false);
        }
    }

    private void SoyuzDrawIcon(DrawingHandleScreen handle, SoyuzCyberwareChipKind kind, Vector2 at, float size, float alpha)
    {
        var ink = SoyuzCyberwareDraw.Back.WithAlpha(alpha);
        var light = Color.White.WithAlpha(alpha);

        switch (kind)
        {
            case SoyuzCyberwareChipKind.Core:
                handle.DrawCircle(at, size * 0.42f, ink);
                handle.DrawCircle(at, size * 0.3f, light);
                handle.DrawCircle(at, size * (0.18f + 0.04f * MathF.Sin(_time * 3f)), SoyuzCyberwareDraw.Accent.WithAlpha(alpha));
                break;
            case SoyuzCyberwareChipKind.Amplifier:
                var triangle = new Vector2[3];
                triangle[0] = at + new Vector2(-size * 0.18f, -size * 0.22f);
                triangle[1] = at + new Vector2(size * 0.24f, 0f);
                triangle[2] = at + new Vector2(-size * 0.18f, size * 0.22f);
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, triangle, ink);
                break;
            case SoyuzCyberwareChipKind.Radiator:
                for (var i = -1; i <= 1; i++)
                {
                    var x = at.X + i * size * 0.2f;
                    handle.DrawRect(new UIBox2(x - size * 0.05f, at.Y - size * 0.24f, x + size * 0.05f, at.Y + size * 0.24f), ink);
                }

                break;
            case SoyuzCyberwareChipKind.Module:
                handle.DrawCircle(at, size * 0.22f, ink);
                handle.DrawCircle(at, size * 0.13f, light);
                break;
        }
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        _hover = SoyuzCellAt(args.RelativePixelPosition);
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _hover = null;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function == EngineKeyFunctions.UIRightClick)
        {
            RotatePressed?.Invoke();
            args.Handle();
        }
        else if (args.Function == EngineKeyFunctions.UIClick && SoyuzCellAt(args.RelativePixelPosition) is { } cell)
        {
            CellClicked?.Invoke(cell);
            args.Handle();
        }
    }
}
