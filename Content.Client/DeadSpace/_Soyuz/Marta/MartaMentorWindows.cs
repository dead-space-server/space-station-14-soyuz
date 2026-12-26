using System;
using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.Marta;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.Marta;

/// <summary>
/// Уведомление наставнику: кто просит помощь, его роль и часы наставника на ней
/// </summary>
public sealed class SoyuzMartaRequestWindow : DefaultWindow
{
    private readonly Label _timer;
    private float _left;

    public SoyuzMartaRequestWindow(SoyuzMartaRequestNotifyEvent ev, Action onAccept)
    {
        Title = Loc.GetString("soyuz-marta-mentor-request-title");
        MinSize = new Vector2(260, 0);
        _left = ev.TtlSeconds;

        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6, Margin = new Thickness(8) };
        box.AddChild(new Label { Text = Loc.GetString("soyuz-marta-mentor-request-body", ("name", ev.Mentee)) });
        box.AddChild(new Label { Text = Loc.GetString("soyuz-marta-mentor-request-role", ("role", ev.Role)) });

        var hours = new Label
        {
            Text = Loc.GetString("soyuz-marta-mentor-request-hours", ("hours", (int) ev.RoleHours)),
        };
        if (ev.Highlight)
            hours.FontColorOverride = Color.FromHex("#7dffb2");
        box.AddChild(hours);

        _timer = new Label();
        box.AddChild(_timer);

        var buttons = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        var accept = new Button { Text = Loc.GetString("soyuz-marta-mentor-request-accept"), HorizontalExpand = true };
        accept.OnPressed += _ =>
        {
            onAccept();
            Close();
        };
        var dismiss = new Button { Text = Loc.GetString("soyuz-marta-mentor-request-dismiss"), HorizontalExpand = true };
        dismiss.OnPressed += _ => Close();
        buttons.AddChild(accept);
        buttons.AddChild(dismiss);
        box.AddChild(buttons);

        Contents.AddChild(box);
        UpdateTimer();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _left -= args.DeltaSeconds;
        UpdateTimer();
    }

    private void UpdateTimer()
    {
        _timer.Text = Loc.GetString("soyuz-marta-mentor-request-timer", ("seconds", Math.Max(0, (int) _left)));
    }
}

/// <summary>
/// Небольшое окно активной сессии: у наставника поле сообщения, метка и завершение, у подопечного жалоба и завершение
/// </summary>
public sealed class SoyuzMartaSessionWindow : DefaultWindow
{
    private readonly Label _time;
    private float _elapsed;

    public SoyuzMartaSessionWindow(SoyuzMartaSessionEvent ev, Action<string> onSend, Action<bool> onPingMode, Action onEnd, Action onReport)
    {
        Title = Loc.GetString("soyuz-marta-mentor-session-title");
        MinSize = new Vector2(280, 0);

        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6, Margin = new Thickness(8) };
        var partnerKey = ev.IsMentor ? "soyuz-marta-mentor-session-mentee" : "soyuz-marta-mentor-session-mentor";
        box.AddChild(new Label { Text = Loc.GetString(partnerKey, ("name", ev.Partner)) });
        box.AddChild(new Label { Text = Loc.GetString("soyuz-marta-mentor-request-role", ("role", ev.Role)) });

        _time = new Label();
        box.AddChild(_time);

        if (ev.IsMentor)
        {
            var input = new LineEdit { PlaceHolder = Loc.GetString("soyuz-marta-mentor-session-input"), HorizontalExpand = true };
            input.OnTextEntered += args =>
            {
                onSend(args.Text);
                input.Text = string.Empty;
            };
            box.AddChild(input);

            var ping = new Button { Text = Loc.GetString("soyuz-marta-mentor-session-ping"), ToggleMode = true };
            ping.OnToggled += args => onPingMode(args.Pressed);
            box.AddChild(ping);
        }
        else
        {
            box.AddChild(new Label { Text = Loc.GetString("soyuz-marta-mentor-session-hint") });

            var report = new Button { Text = Loc.GetString("soyuz-marta-mentor-session-report") };
            report.OnPressed += _ => onReport();
            box.AddChild(report);
        }

        var end = new Button { Text = Loc.GetString("soyuz-marta-mentor-session-end") };
        end.OnPressed += _ => onEnd();
        box.AddChild(end);

        Contents.AddChild(box);
        UpdateTime();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _elapsed += args.DeltaSeconds;
        UpdateTime();
    }

    private void UpdateTime()
    {
        var total = (int) _elapsed;
        _time.Text = Loc.GetString("soyuz-marta-mentor-session-time", ("minutes", total / 60), ("seconds", total % 60));
    }
}

/// <summary>
/// Оценка наставника подопечным после сессии
/// </summary>
public sealed class SoyuzMartaRateWindow : DefaultWindow
{
    public SoyuzMartaRateWindow(Action<bool> onRate)
    {
        Title = Loc.GetString("soyuz-marta-mentor-rate-title");
        MinSize = new Vector2(260, 0);

        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6, Margin = new Thickness(8) };
        box.AddChild(new Label { Text = Loc.GetString("soyuz-marta-mentor-rate-body") });

        var buttons = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        var good = new Button { Text = Loc.GetString("soyuz-marta-mentor-rate-good"), HorizontalExpand = true };
        good.OnPressed += _ =>
        {
            onRate(true);
            Close();
        };
        var bad = new Button { Text = Loc.GetString("soyuz-marta-mentor-rate-bad"), HorizontalExpand = true };
        bad.OnPressed += _ =>
        {
            onRate(false);
            Close();
        };
        buttons.AddChild(good);
        buttons.AddChild(bad);
        box.AddChild(buttons);

        Contents.AddChild(box);
    }
}
