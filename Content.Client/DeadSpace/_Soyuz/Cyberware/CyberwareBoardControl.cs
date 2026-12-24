// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.Cyberware;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

public readonly record struct SoyuzCyberwareBoardShape(List<Vector2i> Cells, Color Color, bool Powered, bool Hot);

/// <summary>Плата: размер клетки подстраивается под размер окна.</summary>
public sealed class SoyuzCyberwareBoardControl : Control
{
    public event Action<Vector2i>? CellClicked;
    public event Action? RotatePressed;

    private int _width;
    private int _height;
    private List<Vector2i> _burnt = new();
    private List<SoyuzCyberwareBoardShape> _shapes = new();
    private List<Vector2i>? _preview;
    private Vector2i? _hover;

    public SoyuzCyberwareBoardControl()
    {
        MouseFilter = MouseFilterMode.Stop;
    }

    public void SoyuzSetBoard(int width, int height, List<Vector2i> burnt, List<SoyuzCyberwareBoardShape> shapes, List<Vector2i>? preview)
    {
        _width = width;
        _height = height;
        _burnt = burnt;
        _shapes = shapes;
        _preview = preview;
    }

    // Дополнительная колонка слева занята разъёмом питания.
    private float SoyuzCellSize => MathF.Floor(MathF.Min(PixelSize.X / (float) (_width + 1), PixelSize.Y / (float) _height));

    private Vector2i? SoyuzCellAt(Vector2 position)
    {
        if (_width == 0 || SoyuzCellSize <= 0)
            return null;

        var x = (int) MathF.Floor(position.X / SoyuzCellSize) - 1;
        var y = (int) MathF.Floor(position.Y / SoyuzCellSize);
        return x >= 0 && y >= 0 && x < _width && y < _height ? new Vector2i(x, y) : null;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (_width == 0 || SoyuzCellSize <= 0)
            return;

        for (var x = 0; x < _width; x++)
        {
            for (var y = 0; y < _height; y++)
            {
                var cell = new Vector2i(x, y);
                var burnt = _burnt.Contains(cell);
                SoyuzFill(handle, cell, burnt ? Color.FromHex("#3a1d16") : Color.FromHex("#123524"), 1f);
            }
        }

        SoyuzFill(handle, new Vector2i(-1, SoyuzCyberwareBoard.SoyuzSource(_height).Y), Color.FromHex("#f2c94c"), 4f);

        foreach (var shape in _shapes)
        {
            foreach (var cell in shape.Cells)
            {
                SoyuzFill(handle, cell, shape.Color, 2f);

                // Метка в центре: жёлтая есть питание, красная перегрев.
                if (shape.Hot)
                    SoyuzFill(handle, cell, Color.Red, SoyuzCellSize * 0.35f);
                else if (shape.Powered)
                    SoyuzFill(handle, cell, Color.Yellow, SoyuzCellSize * 0.42f);
            }
        }

        if (_preview == null || _hover is not { } hover)
            return;

        foreach (var cell in _preview)
        {
            SoyuzFill(handle, cell + hover, Color.White.WithAlpha(0.3f), 2f);
        }
    }

    private void SoyuzFill(DrawingHandleScreen handle, Vector2i cell, Color color, float margin)
    {
        var size = SoyuzCellSize;
        var start = new Vector2((cell.X + 1) * size + margin, cell.Y * size + margin);
        handle.DrawRect(UIBox2.FromDimensions(start, new Vector2(size - margin * 2, size - margin * 2)), color);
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
