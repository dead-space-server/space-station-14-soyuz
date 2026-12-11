// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

/// <summary>Вертикальная сегментная шкала человечности.</summary>
public sealed class HumanityGauge : Control
{
    private const int Segments = 25;
    private const float Gap = 2f;

    private static readonly Color Empty = Color.FromHex("#2a1f14");
    private static readonly Color High = Color.FromHex("#f2b134");
    private static readonly Color Medium = Color.FromHex("#f08a2a");
    private static readonly Color Low = Color.FromHex("#e0443e");

    private float _ratio = 1f;

    public HumanityGauge()
    {
        MinSize = new Vector2(46, 320);
    }

    public void SetValue(float value, float max)
    {
        _ratio = max <= 0f ? 0f : Math.Clamp(value / max, 0f, 1f);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var width = (float) PixelSize.X;
        var height = (float) PixelSize.Y;
        var segmentHeight = (height - Gap * (Segments - 1)) / Segments;
        var filled = (int) MathF.Ceiling(_ratio * Segments);
        var color = _ratio > 0.7f ? High : _ratio > 0.4f ? Medium : Low;

        for (var i = 0; i < Segments; i++)
        {
            var bottom = height - i * (segmentHeight + Gap);
            var box = new UIBox2(new Vector2(0f, bottom - segmentHeight), new Vector2(width, bottom));
            handle.DrawRect(box, i < filled ? color : Empty);
        }
    }
}
