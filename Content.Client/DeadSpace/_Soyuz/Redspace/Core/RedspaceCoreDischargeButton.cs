// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Redspace.Core;

/// <summary>
/// Emergency discharge button: hold to confirm, hazard stripes when ready, cooldown bar afterwards.
/// </summary>
public sealed class RedspaceCoreDischargeButton : Control
{
    private const float HoldSeconds = 2f;
    private const float SentSeconds = 1.8f;
    private const float DeniedSeconds = 1.5f;

    [Dependency] private readonly IResourceCache _cache = default!;

    private static readonly Color Ready = Color.FromHex("#FF5722");
    private static readonly Color Cooling = Color.FromHex("#40C4FF");
    private static readonly Color Disabled = Color.FromHex("#4A5368");

    private readonly Label _title = new();
    private readonly Label _sub = new();

    private bool _holding;
    private float _progress;
    private float _time;
    private float _remaining;
    private float _total;
    private float _amount;
    private bool _lowLevel;
    private float _sent;
    private float _denied;
    private float _wave;

    public event Action? OnActivated;

    private bool Enabled => _remaining <= 0f && !_lowLevel && _sent <= 0f;

    public RedspaceCoreDischargeButton()
    {
        IoCManager.InjectDependencies(this);

        MinSize = new Vector2(420, 84);
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;

        _title.FontOverride = new VectorFont(_cache.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf"), 20);
        _title.HorizontalAlignment = HAlignment.Center;
        _sub.FontOverride = new VectorFont(_cache.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Regular.ttf"), 12);
        _sub.HorizontalAlignment = HAlignment.Center;

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Center,
            HorizontalExpand = true,
        };

        box.AddChild(_title);
        box.AddChild(_sub);
        AddChild(box);
    }

    public void SetState(float cooldownRemaining, float cooldownTotal, bool lowLevel, float amount)
    {
        if (cooldownRemaining > _remaining + 1f)
        {
            _wave = 1f;
            _sent = 0f;
        }

        _remaining = cooldownRemaining;
        _total = MathF.Max(1f, cooldownTotal);
        _lowLevel = lowLevel;
        _amount = amount;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function != EngineKeyFunctions.UIClick || !Enabled)
            return;

        _holding = true;
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (args.Function == EngineKeyFunctions.UIClick)
            _holding = false;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var dt = args.DeltaSeconds;
        _time += dt;
        _wave = MathF.Max(0f, _wave - dt * 0.9f);

        if (_sent > 0f)
        {
            _sent -= dt;
            if (_sent <= 0f && Enabled)
                _denied = DeniedSeconds;
        }

        _denied = MathF.Max(0f, _denied - dt);

        if (_holding && Enabled)
        {
            _progress += dt / HoldSeconds;
            if (_progress >= 1f)
            {
                _progress = 0f;
                _holding = false;
                _sent = SentSeconds;
                OnActivated?.Invoke();
            }
        }
        else
        {
            _progress = MathF.Max(0f, _progress - dt * 2.5f);
        }

        RefreshText();
    }

    private void RefreshText()
    {
        if (_denied > 0f)
        {
            _title.Text = Loc.GetString("redspace-core-discharge-denied");
            _sub.Text = Loc.GetString("redspace-core-no-access");
            _title.FontColorOverride = Ready;
            _sub.FontColorOverride = Color.White;
            return;
        }

        _title.Text = Loc.GetString("redspace-core-discharge-title");
        _title.FontColorOverride = Enabled ? Color.White : Disabled;

        if (_sent > 0f)
        {
            _sub.Text = Loc.GetString("redspace-core-discharge-sent");
            _sub.FontColorOverride = Cooling;
        }
        else if (_remaining > 0f)
        {
            var time = TimeSpan.FromSeconds(Math.Ceiling(_remaining));
            _sub.Text = Loc.GetString("redspace-core-discharge-cooldown", ("time", $"{(int) time.TotalMinutes:00}:{time.Seconds:00}"));
            _sub.FontColorOverride = Cooling;
        }
        else if (_lowLevel)
        {
            _sub.Text = Loc.GetString("redspace-core-discharge-low");
            _sub.FontColorOverride = Disabled;
        }
        else if (_progress > 0.01f)
        {
            _sub.Text = Loc.GetString("redspace-core-discharge-hold", ("percent", (int) (_progress * 100f)));
            _sub.FontColorOverride = Ready;
        }
        else
        {
            _sub.Text = Loc.GetString("redspace-core-discharge-ready", ("amount", (int) _amount), ("seconds", (int) HoldSeconds));
            _sub.FontColorOverride = Ready;
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var scale = UIScale;
        var width = PixelWidth;
        var height = PixelHeight;
        var box = new UIBox2(0, 0, width, height);
        var accent = Enabled ? Ready : _remaining > 0f ? Cooling : Disabled;
        var pulse = 0.5f + 0.5f * MathF.Sin(_time * 4f);

        handle.DrawRect(box, Enabled ? Color.FromHex("#1A0D10") : RedspaceCoreColors.Panel);

        if (Enabled)
        {
            var offset = _time * 24f * scale % (22f * scale);
            for (var x = -height; x < width + height; x += (int) (22f * scale))
            {
                var start = x + offset;
                handle.DrawLine(new Vector2(start, height), new Vector2(start + height, 0f), Ready.WithAlpha(0.09f + 0.05f * pulse));
            }
        }

        if (_remaining > 0f)
        {
            var fill = 1f - _remaining / _total;
            handle.DrawRect(new UIBox2(0, height - 6f * scale, width * fill, height), Cooling.WithAlpha(0.8f));
            handle.DrawRect(new UIBox2(0, 0, width * fill, height), Cooling.WithAlpha(0.08f));
        }

        if (_progress > 0f)
        {
            handle.DrawRect(new UIBox2(0, 0, width * _progress, height), Ready.WithAlpha(0.35f));
            handle.DrawRect(new UIBox2(0, height - 6f * scale, width * _progress, height), Color.White.WithAlpha(0.9f));
        }

        if (_wave > 0f)
        {
            var grow = (1f - _wave) * MathF.Max(width, height) * 0.6f;
            var center = new Vector2(width / 2f, height / 2f);
            for (var i = 0; i < 3; i++)
            {
                var r = grow - i * 14f * scale;
                if (r > 0f)
                    handle.DrawCircle(center, r, Cooling.WithAlpha(0.5f * _wave), false);
            }
        }

        var border = Color.FromHex("#0A0D14");
        handle.DrawRect(box, accent.WithAlpha(Enabled ? 0.6f + 0.4f * pulse : 0.7f), false);
        handle.DrawRect(new UIBox2(2f * scale, 2f * scale, width - 2f * scale, height - 2f * scale), border, false);
    }
}
