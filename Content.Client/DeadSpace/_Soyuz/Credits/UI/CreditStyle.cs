// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client.DeadSpace._Soyuz.Credits.UI;

/// <summary>Общая палитра и рамки окон кредитов</summary>
public static class SoyuzCreditStyle
{
    public static readonly Color Gold = Color.FromHex("#f2c14e");

    public static StyleBoxFlat SoyuzPanel(string background = "#1f1a1c", string border = "#45343a") => new()
    {
        BackgroundColor = Color.FromHex(background),
        BorderColor = Color.FromHex(border),
        BorderThickness = new Thickness(1),
    };

    public static StyleBoxFlat SoyuzCard(string accent, string background = "#1f1a1c") => new()
    {
        BackgroundColor = Color.FromHex(background),
        BorderColor = Color.FromHex(accent),
        BorderThickness = new Thickness(4, 0, 0, 0),
    };

    public static void SoyuzInput(params LineEdit[] inputs)
    {
        foreach (var input in inputs)
        {
            var box = SoyuzPanel("#141112");
            box.SetContentMarginOverride(StyleBox.Margin.Horizontal, 8);
            box.SetContentMarginOverride(StyleBox.Margin.Vertical, 4);
            input.StyleBoxOverride = box;
        }
    }
}
