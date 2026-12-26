using System;
using System.Collections.Generic;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Marta;

/// <summary>
/// Фиолетовые пульсирующие метки наставника в мире
/// </summary>
public sealed class SoyuzMartaMarkerOverlay : Overlay
{
    private static readonly Color Violet = Color.FromHex("#b69cff");

    private readonly IGameTiming _timing;
    private readonly List<(MapCoordinates Position, TimeSpan Expires)> _markers = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public SoyuzMartaMarkerOverlay(IGameTiming timing)
    {
        _timing = timing;
    }

    public void Add(MapCoordinates position, TimeSpan lifetime)
    {
        _markers.Add((position, _timing.CurTime + lifetime));
    }

    public void Clear()
    {
        _markers.Clear();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var now = _timing.CurTime;
        _markers.RemoveAll(m => now >= m.Expires);

        var handle = args.WorldHandle;
        foreach (var (position, expires) in _markers)
        {
            if (position.MapId != args.MapId)
                continue;

            var left = (float) (expires - now).TotalSeconds;
            var fade = Math.Clamp(left / 2f, 0f, 1f);
            var pulse = 0.55f + 0.15f * MathF.Sin((float) now.TotalSeconds * 6f);

            handle.DrawCircle(position.Position, pulse, Violet.WithAlpha(0.9f * fade), false);
            handle.DrawCircle(position.Position, pulse * 0.45f, Violet.WithAlpha(0.35f * fade));
            handle.DrawLine(position.Position + new Vector2(0f, 1.6f), position.Position + new Vector2(0f, 0.7f), Violet.WithAlpha(fade));
            handle.DrawLine(position.Position + new Vector2(-0.25f, 0.95f), position.Position + new Vector2(0f, 0.7f), Violet.WithAlpha(fade));
            handle.DrawLine(position.Position + new Vector2(0.25f, 0.95f), position.Position + new Vector2(0f, 0.7f), Violet.WithAlpha(fade));
        }
    }
}

/// <summary>
/// Прозрачный слой под окнами: клик по миру ставит метку, правая кнопка отменяет режим
/// </summary>
public sealed class SoyuzMartaPingCapture : Control
{
    private readonly IEyeManager _eye;
    private readonly Action<MapCoordinates> _picked;
    private readonly Action _cancelled;

    public SoyuzMartaPingCapture(IEyeManager eye, Action<MapCoordinates> picked, Action cancelled)
    {
        _eye = eye;
        _picked = picked;
        _cancelled = cancelled;
        MouseFilter = MouseFilterMode.Stop;
        HorizontalExpand = true;
        VerticalExpand = true;
        OnKeyBindDown += OnClick;
    }

    private void OnClick(GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.UIClick)
        {
            args.Handle();
            _picked(_eye.PixelToMap(args.PointerLocation));
        }
        else if (args.Function == EngineKeyFunctions.UIRightClick)
        {
            args.Handle();
            _cancelled();
        }
    }
}
