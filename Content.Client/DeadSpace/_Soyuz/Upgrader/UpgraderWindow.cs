// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Numerics;
using Content.Shared.DeadSpace._Soyuz.Upgrader;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Upgrader;

public sealed class UpgraderWindow : DefaultWindow
{
    public event Action<int>? MultiplierSelected;
    public event Action<string>? TargetSelected;
    public event Action? StartPressed;
    public event Action? EjectPressed;

    private readonly Label _stake = new() { Text = string.Empty };
    private readonly BoxContainer _multipliers = new() { Orientation = BoxContainer.LayoutOrientation.Horizontal };
    private readonly BoxContainer _targets = new() { Orientation = BoxContainer.LayoutOrientation.Vertical };
    private readonly UpgraderWheel _wheel = new();
    private readonly Label _chance = new();
    private readonly Label _result = new();
    private readonly Button _start = new();
    private readonly Button _eject = new();

    public UpgraderWindow()
    {
        MinSize = new Vector2(440, 600);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalExpand = true,
            SeparationOverride = 6,
            Margin = new Thickness(8),
        };

        var scroll = new ScrollContainer
        {
            VerticalExpand = true,
            HScrollEnabled = false,
            MinHeight = 130,
        };
        scroll.AddChild(_targets);

        _start.Text = Loc.GetString("soyuz-upgrader-start");
        _eject.Text = Loc.GetString("soyuz-upgrader-eject");
        _start.OnPressed += _ => StartPressed?.Invoke();
        _eject.OnPressed += _ => EjectPressed?.Invoke();

        var buttons = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        _start.HorizontalExpand = true;
        _eject.HorizontalExpand = true;
        buttons.AddChild(_start);
        buttons.AddChild(_eject);

        root.AddChild(_stake);
        root.AddChild(new Label { Text = Loc.GetString("soyuz-upgrader-multiplier") });
        root.AddChild(_multipliers);
        root.AddChild(new Label { Text = Loc.GetString("soyuz-upgrader-prizes") });
        root.AddChild(scroll);
        root.AddChild(_wheel);
        root.AddChild(_chance);
        root.AddChild(_result);
        root.AddChild(buttons);

        Contents.AddChild(root);
    }

    public void Update(UpgraderBoundUserInterfaceState state)
    {
        Title = Resolve(state.Title);

        if (state.ItemName == null)
            _stake.Text = Loc.GetString("soyuz-upgrader-no-item");
        else if (state.StakePrice <= 0)
            _stake.Text = Loc.GetString("soyuz-upgrader-no-price", ("name", state.ItemName));
        else
            _stake.Text = Loc.GetString("soyuz-upgrader-item", ("name", state.ItemName), ("price", state.StakePrice.ToString("F0")));

        _multipliers.RemoveAllChildren();
        for (var i = 0; i < state.Multipliers.Count; i++)
        {
            var index = i;
            var entry = state.Multipliers[i];
            var button = new Button
            {
                Text = Loc.GetString("soyuz-upgrader-multiplier-button", ("mult", entry.Multiplier.ToString("0.##")), ("chance", (entry.Chance * 100f).ToString("0.#"))),
                ToggleMode = true,
                Pressed = i == state.SelectedMultiplier,
                Disabled = state.Spinning,
                HorizontalExpand = true,
            };
            button.OnPressed += _ => MultiplierSelected?.Invoke(index);
            _multipliers.AddChild(button);
        }

        _targets.RemoveAllChildren();
        if (state.ItemName == null || state.StakePrice <= 0)
        {
            _targets.AddChild(new Label { Text = Loc.GetString("soyuz-upgrader-need-item") });
        }
        else if (state.Targets.Count == 0)
        {
            _targets.AddChild(new Label { Text = Loc.GetString("soyuz-upgrader-no-prizes") });
        }
        else
        {
            foreach (var target in state.Targets)
            {
                var proto = target.Proto;
                var button = new Button
                {
                    Text = Loc.GetString("soyuz-upgrader-prize-button", ("name", target.Name), ("price", target.Price.ToString("F0"))),
                    ToggleMode = true,
                    Pressed = proto == state.SelectedTarget,
                    Disabled = state.Spinning,
                    HorizontalExpand = true,
                };
                button.OnPressed += _ => TargetSelected?.Invoke(proto);
                _targets.AddChild(button);
            }
        }

        _wheel.Set(state.Chance, state.Spinning, state.SpinStart, state.SpinEnd, state.Won, state.Roll, state.Result);
        _chance.Text = Loc.GetString("soyuz-upgrader-chance", ("chance", (state.Chance * 100f).ToString("0.#")));

        switch (state.Result)
        {
            case UpgraderResult.Won:
                _result.Text = Loc.GetString("soyuz-upgrader-win");
                _result.FontColorOverride = Color.FromHex("#3cb371");
                break;
            case UpgraderResult.Lost:
                _result.Text = Loc.GetString("soyuz-upgrader-lose");
                _result.FontColorOverride = Color.FromHex("#cd5c5c");
                break;
            default:
                _result.Text = string.Empty;
                break;
        }

        _start.Disabled = state.Spinning || state.SelectedTarget == null || state.StakePrice <= 0;
        _eject.Disabled = state.Spinning || state.ItemName == null;
    }

    private static string Resolve(string textOrKey)
    {
        return Loc.TryGetString(textOrKey, out var text) ? text : textOrKey;
    }
}
