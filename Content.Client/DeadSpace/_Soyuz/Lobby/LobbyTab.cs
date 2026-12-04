// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Lobby;

public sealed class LobbyTab : Control
{
    private const float Speed = 11f;
    private const float ExitGrace = 0.12f;
    private const float Chamfer = 9f;
    private const float Bar = 4f;
    private const float MinCollapsed = 46f;

    private static readonly Color NormalFill = Color.FromHex("#1f0809e6");
    private static readonly Color HoverFill = Color.FromHex("#4a1014f2");
    private static readonly Color ActiveFill = Color.FromHex("#123828f2");
    private static readonly Color DisabledFill = Color.FromHex("#140606cc");

    private static readonly Color NormalAccent = Color.FromHex("#7a1014");
    private static readonly Color HoverAccent = Color.FromHex("#d03a3f");
    private static readonly Color ActiveAccent = Color.FromHex("#7dffb2");
    private static readonly Color DisabledAccent = Color.FromHex("#3d1d1d");

    private static readonly Color NormalText = Color.FromHex("#e3c4c4");
    private static readonly Color HoverText = Color.FromHex("#ffffff");
    private static readonly Color ActiveText = Color.FromHex("#c8ffe0");
    private static readonly Color DisabledText = Color.FromHex("#7d6060");

    private readonly TabFade _fade;

    private BaseButton? _button;
    private bool _ready;
    private bool _hover;
    private bool _mirrored;
    private float _progress;
    private float _curWidth;
    private float _lastFull;
    private float _exitTimer;
    private Color _fill = NormalFill;
    private Color _accent = NormalAccent;
    private Color _text = NormalText;

    /// <summary>Закладка в покое свёрнута и разворачивается при наведении</summary>
    public bool Collapsible { get; set; } = true;

    /// <summary>Какая часть текста видна у свёрнутой закладки</summary>
    public float CollapsedFraction { get; set; } = 0.5f;

    public LobbyTab()
    {
        _fade = new TabFade(this);
    }

    public void Tick(float dt, bool mirrored)
    {
        _button ??= FindButton();
        if (_button == null)
            return;

        _mirrored = mirrored;

        if (!_ready)
            Setup(_button);

        if (Visible != _button.Visible)
            Visible = _button.Visible;

        if (_exitTimer > 0f)
        {
            _exitTimer -= dt;
            if (_exitTimer <= 0f)
                _hover = false;
        }

        var active = _button.ToggleMode && _button.Pressed;
        var disabled = _button.Disabled && !active;
        var open = _hover || active;

        var smooth = 1f - MathF.Exp(-dt * Speed);
        var target = open ? 1f : 0f;
        _progress += (target - _progress) * smooth;
        if (Math.Abs(_progress - target) < 0.003f)
            _progress = target;

        Color fill, accent, text;
        if (active)
        {
            fill = ActiveFill;
            accent = ActiveAccent;
            text = ActiveText;
        }
        else if (disabled)
        {
            fill = _hover ? NormalFill : DisabledFill;
            accent = DisabledAccent;
            text = DisabledText;
        }
        else if (_hover)
        {
            fill = HoverFill;
            accent = HoverAccent;
            text = HoverText;
        }
        else
        {
            fill = NormalFill;
            accent = NormalAccent;
            text = NormalText;
        }

        _fill = Approach(_fill, fill, smooth);
        _accent = Approach(_accent, accent, smooth);
        _text = Approach(_text, text, smooth);

        if (_button is not Button label)
            return;

        if (label.Label.FontColorOverride != _text)
            label.Label.FontColorOverride = _text;

        if (!Collapsible)
            return;

        var textWidth = label.Label.DesiredSize.X;
        var margin = LabelMargin(mirrored);
        var collapsed = MathF.Round(Math.Max(MinCollapsed, margin + textWidth * CollapsedFraction));
        var full = MathF.Round(Math.Max(textWidth + margin + Chamfer + 16f, collapsed));

        if (Math.Abs(full - _lastFull) > 0.5f)
        {
            _lastFull = full;
            SetWidth = full;
        }

        _curWidth = MathF.Round(collapsed + (full - collapsed) * _progress);
        _button.SetWidth = _curWidth;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (!Layout(out var ox, out var w, out var h, out var scale))
            return;

        var c = Chamfer * scale;
        var bar = Bar * scale;
        var step = Math.Max(1f, MathF.Round(scale));

        for (var y = 0f; y < h; y += step)
        {
            var inset = InsetAt(y + step / 2f, h, c);
            var x0 = _mirrored ? inset : 0f;
            var x1 = _mirrored ? w : w - inset;
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(ox + x0, y), new Vector2(x1 - x0, Math.Min(step, h - y))), _fill);
        }

        var barX = _mirrored ? w - bar : 0f;
        handle.DrawRect(UIBox2.FromDimensions(new Vector2(ox + barX, 0f), new Vector2(bar, h)), _accent);

        const int glowSteps = 8;
        for (var i = 0; i < glowSteps; i++)
        {
            var alpha = 0.28f * _progress * (1f - i / (float) glowSteps);
            var offset = bar + i * 2f * scale;
            var gx = _mirrored ? w - offset - 2f * scale : offset;
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(ox + gx, 0f), new Vector2(2f * scale, h)), _accent.WithAlpha(alpha));
        }

        var line = _accent.WithAlpha(0.45f + 0.55f * _progress);
        handle.DrawLine(P(ox, w, 0f, 0.5f), P(ox, w, w - c, 0.5f), line);
        handle.DrawLine(P(ox, w, w - c, 0.5f), P(ox, w, w - 0.5f, c), line);
        handle.DrawLine(P(ox, w, w - 0.5f, c), P(ox, w, w - 0.5f, h - c), line);
        handle.DrawLine(P(ox, w, w - 0.5f, h - c), P(ox, w, w - c, h - 0.5f), line);
        handle.DrawLine(P(ox, w, w - c, h - 0.5f), P(ox, w, 0f, h - 0.5f), line);
    }

    private bool Layout(out float ox, out float w, out float h, out float scale)
    {
        var fullWidth = (float) PixelWidth;
        h = PixelHeight;
        scale = Size.Y > 0f ? h / Size.Y : 1f;
        w = Collapsible ? Math.Min(fullWidth, MathF.Round(_curWidth * scale)) : fullWidth;
        ox = _mirrored ? fullWidth - w : 0f;
        return w >= 4f && h >= 4f;
    }

    private Vector2 P(float ox, float w, float x, float y)
    {
        return new Vector2(ox + (_mirrored ? w - x : x), y);
    }

    private static float InsetAt(float y, float h, float c)
    {
        if (y < c)
            return c - y;

        return y > h - c ? y - (h - c) : 0f;
    }

    private float LabelMargin(bool mirrored)
    {
        if (!Collapsible)
            return Bar + 8f;

        return mirrored ? Chamfer + 12f : Bar + 12f;
    }

    private BaseButton? FindButton()
    {
        foreach (var child in Children)
        {
            if (child is BaseButton button)
                return button;
        }

        return null;
    }

    private void Setup(BaseButton button)
    {
        _ready = true;

        button.RectClipContent = true;
        button.HorizontalAlignment = Collapsible && _mirrored ? HAlignment.Right : (Collapsible ? HAlignment.Left : HAlignment.Stretch);
        button.OnMouseEntered += _ =>
        {
            _hover = true;
            _exitTimer = 0f;
        };
        button.OnMouseExited += _ => _exitTimer = ExitGrace;

        if (button is Button text)
            text.Label.Align = Collapsible ? Label.AlignMode.Left : Label.AlignMode.Center;

        if (button is ContainerButton container)
        {
            container.StyleBoxOverride = new StyleBoxFlat
            {
                BackgroundColor = new Color(0f, 0f, 0f, 0f),
                ContentMarginLeftOverride = LabelMargin(_mirrored),
                ContentMarginRightOverride = Collapsible ? 0 : Chamfer + 6f,
                ContentMarginTopOverride = 6,
                ContentMarginBottomOverride = 6,
            };
        }

        HorizontalAlignment = Collapsible && _mirrored ? HAlignment.Right : (Collapsible ? HAlignment.Left : HAlignment.Stretch);
        AddChild(_fade);
    }

    private static Color Approach(Color current, Color target, float t)
    {
        var result = new Color(
            current.R + (target.R - current.R) * t,
            current.G + (target.G - current.G) * t,
            current.B + (target.B - current.B) * t,
            current.A + (target.A - current.A) * t);

        var diff = Math.Abs(result.R - target.R) + Math.Abs(result.G - target.G)
                   + Math.Abs(result.B - target.B) + Math.Abs(result.A - target.A);

        return diff < 0.01f ? target : result;
    }

    /// <summary>
    /// Градиент поверх текста, который растворяет обрезанный край у свёрнутой закладки
    /// </summary>
    private sealed class TabFade : Control
    {
        private readonly LobbyTab _owner;

        public TabFade(LobbyTab owner)
        {
            _owner = owner;
            MouseFilter = MouseFilterMode.Ignore;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            if (!_owner.Collapsible)
                return;

            var strength = 1f - _owner._progress;
            if (strength <= 0.01f || !_owner.Layout(out var ox, out var w, out var h, out var scale))
                return;

            var c = Chamfer * scale;
            var edge = _owner._mirrored ? Bar * scale : 1f;
            var fadeWidth = Math.Min(w * 0.5f, 34f * scale);

            const int steps = 12;
            var seg = fadeWidth / steps;
            for (var i = 0; i < steps; i++)
            {
                var t = (i + 1f) / steps;
                var alpha = Math.Clamp(strength * t * t, 0f, 1f);
                var x = ox + w - edge - fadeWidth + i * seg;
                handle.DrawRect(UIBox2.FromDimensions(new Vector2(x, c), new Vector2(seg + 1f, h - c * 2f)), _owner._fill.WithAlpha(alpha));
            }
        }
    }
}
