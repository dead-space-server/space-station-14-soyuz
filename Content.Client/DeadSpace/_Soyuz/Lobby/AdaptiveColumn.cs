// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Lobby;

/// <summary>
/// Обёртка для элемента адаптивной колонки. Priority = 0 никогда не скрывается,
/// чем больше число, тем раньше элемент скрывается, когда не хватает места.
/// MinFit = сколько высоты достаточно для гибкого элемента (например, списка с прокруткой)
/// </summary>
public sealed class AdaptiveSlot : Control
{
    public int Priority { get; set; }

    public float MinFit { get; set; }

    /// <summary>Высота, которая нужна элементу целиком, без обрезки под доступное место</summary>
    public float NaturalHeight { get; private set; } = 60f;

    public float FitHeight => MinFit > 0f ? System.Math.Min(NaturalHeight, MinFit) : NaturalHeight;

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = base.MeasureOverride(new Vector2(availableSize.X, float.PositiveInfinity));
        NaturalHeight = size.Y;
        return size;
    }
}

/// <summary>
/// Вертикальная колонка, которая сама прячет менее важные элементы (AdaptiveSlot), если не хватает высоты,
/// и возвращает их, когда место появляется. IgnoreContentHeight = содержимое не раздувает колонку,
/// она занимает только выделенное ей место
/// </summary>
[Virtual]
public class AdaptiveColumn : BoxContainer
{
    private const float ShowMargin = 24f;
    private const float Cooldown = 0.25f;

    private float _cooldown;

    public bool IgnoreContentHeight { get; set; }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        return IgnoreContentHeight ? new Vector2(size.X, 0f) : size;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Adapt(args.DeltaSeconds);
    }

    private void Adapt(float dt)
    {
        AdaptiveSlot? hide = null;
        AdaptiveSlot? show = null;
        var total = 0f;
        var visible = 0;

        foreach (var child in Children)
        {
            if (child is AdaptiveSlot slot)
            {
                if (slot.Visible)
                {
                    if (slot.Priority > 0 && (hide == null || slot.Priority > hide.Priority))
                        hide = slot;
                }
                else if (slot.Priority > 0 && (show == null || slot.Priority < show.Priority))
                {
                    show = slot;
                }
            }

            if (!child.Visible)
                continue;

            total += child is AdaptiveSlot fit ? fit.FitHeight : child.DesiredSize.Y;
            visible++;
        }

        _cooldown -= dt;
        if (_cooldown > 0f)
            return;

        var available = Size.Y;
        if (available < 1f)
            return;

        var separation = (float) (SeparationOverride ?? 0);
        total += separation * System.Math.Max(0, visible - 1);

        if (total > available + 1f && hide != null)
        {
            hide.Visible = false;
            _cooldown = Cooldown;
            return;
        }

        if (show != null && total + show.FitHeight + separation + ShowMargin <= available)
        {
            show.Visible = true;
            _cooldown = Cooldown;
        }
    }
}
