// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSES/LICENSE.TXT
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Shared.DeadSpace._Soyuz.Painting;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.DeadSpace._Soyuz.Painting;

public sealed class ArtistExhibitionBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    protected override void Open()
    {
        base.Open();

        // The wall sprite and the viewer share the same texture. No drawing state is sent to clients.
        if (!EntMan.System<SpriteSystem>().TryGetLayer(Owner, ArtistCanvasVisualLayers.Drawing, out var layer, false) ||
            layer.Texture is not { } painting)
        {
            Close();
            return;
        }

        var meta = EntMan.GetComponent<MetaDataComponent>(Owner);
        var window = this.CreateWindow<ArtistExhibitionWindow>();
        window.Title = meta.EntityName;
        window.Artwork.Texture = painting;
        window.Caption.Text = meta.EntityDescription;
    }
}

public sealed partial class ArtistExhibitionWindow : FancyWindow
{
    internal readonly TextureRect Artwork = new()
    {
        CanShrink = true,
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        VerticalExpand = true,
    };

    internal readonly Label Caption = new()
    {
        Align = Label.AlignMode.Center,
        FontColorOverride = Color.FromHex("#F2C98C"),
        Margin = new Thickness(0, 6),
    };

    public ArtistExhibitionWindow()
    {
        MinSize = new Vector2(340, 420);
        SetSize = new Vector2(460, 580);
        var backdrop = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat(Color.FromHex("#151C26")),
        };
        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(10),
        };
        body.AddChild(Artwork);
        body.AddChild(Caption);
        backdrop.AddChild(body);
        ContentsContainer.AddChild(backdrop);
    }
}
