// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Marta;

/// <summary>
/// Экран с портретом Марты: сканлайны, бегущая полоса, глитч при смене состояния,
/// шум вместо портрета, если картинки нет
/// </summary>
public sealed class MartaPortrait : Control
{
    private static readonly Color DefaultAccent = Color.FromHex("#a888ff");

    private Texture? _texture;
    private Color _accent = DefaultAccent;
    private float _time;
    private float _glitch;

    public MartaPortrait()
    {
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
    }

    public void SetPortrait(Texture? texture, Color accent)
    {
        _texture = texture;
        _accent = accent;
        Glitch(0.35f);
    }

    public void Glitch(float seconds)
    {
        _glitch = Math.Max(_glitch, seconds);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _time += args.DeltaSeconds;
        if (_glitch > 0)
            _glitch -= args.DeltaSeconds;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var w = (float) PixelWidth;
        var h = (float) PixelHeight;
        if (w <= 0 || h <= 0)
            return;

        var full = UIBox2.FromDimensions(Vector2.Zero, new Vector2(w, h));
        handle.DrawRect(full, new Color(0.02f, 0.01f, 0.05f));

        if (_texture != null)
            DrawPortrait(handle, _texture, w, h);
        else
            DrawNoise(handle, w, h);

        DrawOverlay(handle, w, h);
        handle.DrawRect(full, _accent.WithAlpha(0.7f), false);
    }

    private void DrawPortrait(DrawingHandleScreen handle, Texture tex, float w, float h)
    {
        var scale = Math.Min(w / tex.Width, h / tex.Height);
        var size = new Vector2(tex.Width * scale, tex.Height * scale);
        var pos = new Vector2((w - size.X) / 2f, (h - size.Y) / 2f);

        if (_glitch <= 0)
        {
            handle.DrawTextureRect(tex, UIBox2.FromDimensions(pos, size));
            return;
        }

        var power = Math.Min(1f, _glitch * 4f);
        var shift = new Vector2(MathF.Sin(_time * 90f) * 5f * power, 0f);
        handle.DrawTextureRect(tex, UIBox2.FromDimensions(pos + shift, size), _accent.WithAlpha(0.6f));
        handle.DrawTextureRect(tex, UIBox2.FromDimensions(pos - shift, size), Color.White.WithAlpha(0.7f));

        var rng = new Random((int) (_time * 30f));
        for (var i = 0; i < 3; i++)
        {
            var y = rng.NextSingle() * h;
            var bar = 3f + rng.NextSingle() * 9f;
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(0, y), new Vector2(w, bar)), _accent.WithAlpha(0.28f * power));
        }
    }

    private void DrawNoise(DrawingHandleScreen handle, float w, float h)
    {
        var rng = new Random((int) (_time * 14f));
        for (var i = 0; i < 70; i++)
        {
            var x = rng.NextSingle() * w;
            var y = rng.NextSingle() * h;
            var width = 4f + rng.NextSingle() * 36f;
            var height = 1f + rng.NextSingle() * 3f;
            var shade = 0.15f + rng.NextSingle() * 0.5f;
            var color = new Color(shade * 0.6f, shade * 0.4f, shade, 0.55f);
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(x, y), new Vector2(width, height)), color);
        }
    }

    private void DrawOverlay(DrawingHandleScreen handle, float w, float h)
    {
        var line = new Color(0f, 0f, 0f, 0.3f);
        for (var y = 0f; y < h; y += 3f)
        {
            handle.DrawLine(new Vector2(0, y), new Vector2(w, y), line);
        }

        var band = h * 0.18f;
        var bandY = (_time * 36f) % (h + band) - band;
        handle.DrawRect(UIBox2.FromDimensions(new Vector2(0, bandY), new Vector2(w, band)), _accent.WithAlpha(0.07f));
    }
}
