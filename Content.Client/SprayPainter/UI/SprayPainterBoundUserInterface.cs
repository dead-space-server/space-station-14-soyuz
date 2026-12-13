using Content.Shared.Decals;
using Content.Shared.SprayPainter;
using Content.Shared.SprayPainter.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.SprayPainter.UI;

/// <summary>
/// A BUI for a spray painter. Allows selecting pipe colours, decals, and paintable object types sorted by category.
/// </summary>
public sealed class SprayPainterBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private SprayPainterWindow? _window;

    protected override void Open()
    {
        base.Open();

        if (_window == null)
        {
            _window = this.CreateWindow<SprayPainterWindow>();

            _window.OnSpritePicked += OnSpritePicked;
            _window.OnSetPipeColor += OnSetPipeColor;
            _window.OnTabChanged += OnTabChanged;
            _window.OnDecalChanged += OnDecalChanged;
            _window.OnDecalColorChanged += OnDecalColorChanged;
            _window.OnDecalAngleChanged += OnDecalAngleChanged;
            _window.OnDecalSnapChanged += OnDecalSnapChanged;
            _window.OnDecalColorPickerToggled += OnDecalColorPickerToggled;
        }

        var sprayPainter = EntMan.System<SprayPainterSystem>();

        // DS14-start
        if (EntMan.TryGetComponent(Owner, out SprayPainterComponent? sprayPainterComp))
        {
            var filteredGroups = sprayPainter.GetFilteredPaintableGroups(sprayPainterComp);
            var filteredStyles = sprayPainter.GetFilteredPaintableStyles(sprayPainterComp);
            // DS14-Soyuz: Filter decals and tabs by the component on this specific tool.
            var filteredDecals = sprayPainter.GetFilteredDecals(sprayPainterComp);
            _window.PopulateCategories(filteredStyles, filteredGroups, filteredDecals, sprayPainterComp.DecalOnly);
        }
        // DS14-end

        Update();

        if (EntMan.TryGetComponent(Owner, out SprayPainterComponent? sprayPainterComponent))
            _window.SetSelectedTab(sprayPainterComponent.SelectedTab);
    }

    public override void Update()
    {
        if (_window == null)
            return;

        if (!EntMan.TryGetComponent(Owner, out SprayPainterComponent? sprayPainter))
            return;

        // DS14-Soyuz-start: A blueprint tool has no pipe or object-painting controls.
        // Ezio50-start — Ezio Custom License v1.0 — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE
        if (!sprayPainter.DecalOnly)
        {
            _window.PopulateColors(sprayPainter.ColorPalette);
            if (sprayPainter.PickedColor != null)
                _window.SelectColor(sprayPainter.PickedColor);
            _window.SetSelectedStyles(sprayPainter.StylesByGroup);
        }
        // Ezio50-end
        // DS14-Soyuz-end
        _window.SetSelectedDecal(sprayPainter.SelectedDecal);
        _window.SetDecalAngle(sprayPainter.SelectedDecalAngle);
        // DS14-Soyuz: Hide color editing for blueprints while preserving rotation.
        _window.SetDecalColorEditing(sprayPainter.DecalColorEditable, sprayPainter.FixedDecalColor);
        _window.SetDecalColor(sprayPainter.SelectedDecalColor);
        _window.SetDecalSnap(sprayPainter.SnapDecals);
        _window.SetDecalColorPicker(sprayPainter.ColorPickerEnabled);
    }

    private void OnDecalSnapChanged(bool snap)
    {
        SendPredictedMessage(new SprayPainterSetDecalSnapMessage(snap));
    }

    private void OnDecalAngleChanged(int angle)
    {
        SendPredictedMessage(new SprayPainterSetDecalAngleMessage(angle));
    }

    private void OnDecalColorChanged(Color? color)
    {
        SendPredictedMessage(new SprayPainterSetDecalColorMessage(color));
    }

    private void OnDecalChanged(ProtoId<DecalPrototype> protoId)
    {
        SendPredictedMessage(new SprayPainterSetDecalMessage(protoId));
    }

    private void OnTabChanged(int index, bool isSelectedTabWithDecals)
    {
        SendPredictedMessage(new SprayPainterTabChangedMessage(index, isSelectedTabWithDecals));
    }

    private void OnSpritePicked(string group, string style)
    {
        SendPredictedMessage(new SprayPainterSetPaintableStyleMessage(group, style));
    }

    private void OnSetPipeColor(ItemList.ItemListSelectedEventArgs args)
    {
        var key = _window?.IndexToColorKey(args.ItemIndex);
        SendPredictedMessage(new SprayPainterSetPipeColorMessage(key));
    }

    private void OnDecalColorPickerToggled(bool toggle)
    {
        SendPredictedMessage(new SprayPainterSetDecalColorPickerMessage(toggle));
    }
}
