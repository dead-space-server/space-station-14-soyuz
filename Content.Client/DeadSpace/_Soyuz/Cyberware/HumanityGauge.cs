// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

/// <summary>Вертикальная шкала человечности в виде двух столбцов рисок, с отметками порогов и маркером текущего уровня.</summary>
public sealed class SoyuzHumanityGauge : Control
{
    private const int Rows = 40;
    private const float Pad = 6f;

    private static readonly Color Empty = Color.FromHex("#2b2018");
    private static readonly Color Low = Color.FromHex("#e0443e");
    private static readonly Color High = Color.FromHex("#f6c24a");
    private static readonly Color Marker = Color.FromHex("#fff1b8");
    private static readonly Color Threshold = Color.FromHex("#ff6a5a");

    private readonly List<float> _thresholds = new();
    private float _ratio = 1f;
    private float _max = 100f;
    private bool _disabled;
    private float _k = 1f;

    public SoyuzHumanityGauge()
    {
        MinSize = new Vector2(80, 340);
    }

    public void SoyuzSetScale(float scale)
    {
        _k = scale;
        MinSize = new Vector2(80f * scale, 340f * scale);
    }

    /// <summary>Человечность отключена: шкала рисуется пустой, без порогов и маркера.</summary>
    public bool Disabled
    {
        get => _disabled;
        set => _disabled = value;
    }

    public void SetValue(float value, float max, List<float> thresholds)
    {
        _max = max <= 0f ? 1f : max;
        _ratio = Math.Clamp(value / _max, 0f, 1f);
        _thresholds.Clear();
        _thresholds.AddRange(thresholds);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var width = (float) PixelSize.X;
        var height = (float) PixelSize.Y;
        var usable = height - Pad * 2f;
        var rowHeight = usable / Rows;
        var filled = (int) MathF.Round(_ratio * Rows);

        for (var i = 0; i < Rows; i++)
        {
            var bottom = height - Pad - i * rowHeight;
            var top = bottom - rowHeight + 2f;
            var color = Color.InterpolateBetween(Low, High, (float) i / Rows);
            var length = MathF.Max(4f, i % 2 == 0 ? width - 26f * _k : width - 44f * _k);
            var box = new UIBox2(new Vector2(10f * _k, top), new Vector2(10f * _k + length, bottom - 0.5f));
            handle.DrawRect(box, !_disabled && i < filled ? color : Empty);
        }

        if (_disabled)
            return;

        foreach (var threshold in _thresholds)
        {
            var y = height - Pad - Math.Clamp(threshold / _max, 0f, 1f) * usable;
            handle.DrawRect(new UIBox2(new Vector2(0f, y - 1f), new Vector2(8f * _k, y + 1f)), Threshold);
        }

        var level = height - Pad - _ratio * usable;
        var m = _k;
        handle.DrawRect(new UIBox2(new Vector2(width - 14f * m, level - 1.5f * m), new Vector2(width, level + 1.5f * m)), Marker);
        handle.DrawRect(new UIBox2(new Vector2(width - 10f * m, level - 4.5f * m), new Vector2(width, level - 1.5f * m)), Marker);
        handle.DrawRect(new UIBox2(new Vector2(width - 10f * m, level + 1.5f * m), new Vector2(width, level + 4.5f * m)), Marker);
    }
}
