// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.DeadSpace._Soyuz.Credits.UI;

public sealed class SoyuzCreditButton : Button
{
    private bool _active;

    public bool SoyuzActive
    {
        get => _active;
        set
        {
            _active = value;
            SoyuzRestyle();
        }
    }

    public SoyuzCreditButton()
    {
        SoyuzRestyle();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        SoyuzRestyle();
    }

    private void SoyuzRestyle()
    {
        var (background, border) = DrawMode switch
        {
            DrawModeEnum.Disabled => ("#242021", "#342e30"),
            DrawModeEnum.Pressed => ("#6d151a", "#f2c14e"),
            DrawModeEnum.Hover => ("#a8272e", "#f2c14e"),
            _ => _active ? ("#8e1f24", "#f2c14e") : ("#3a2529", "#6e4248"),
        };

        var box = SoyuzCreditStyle.SoyuzPanel(background, border);
        box.SetContentMarginOverride(StyleBox.Margin.Horizontal, 10);
        box.SetContentMarginOverride(StyleBox.Margin.Vertical, 4);
        StyleBoxOverride = box;
    }
}
