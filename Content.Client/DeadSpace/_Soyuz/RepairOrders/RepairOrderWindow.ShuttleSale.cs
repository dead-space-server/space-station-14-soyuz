// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Content.Shared.Maps;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.DeadSpace._Soyuz.RepairOrders;

public sealed partial class RepairOrderWindow
{
    private const int ShuttleSaleTab = 3;
    private static readonly Color ShuttleSaleError = Color.FromHex("#FF7772");
    private readonly Dictionary<int, ContainerButton> _shuttleSaleCards = new();
    private int? _selectedShuttleSaleOffer;
    private FancyWindow? _shuttleSaleDialog;
    private int _shuttleSaleDialogQuote;
    private FancyWindow? _shuttleAppraisalDialog;
    private BoxContainer? _shuttleAppraisalRows;
    private RepairShuttleSaleAppraisalEntry[]? _displayedAppraisal;
    public event Action? OnShuttleSaleRefresh;
    public event Action<RepairShuttleSaleConfirmMessage>? OnShuttleSaleConfirm;

    private void InitializeShuttleSale()
    {
        ShuttleSaleRefresh.OnPressed += _ => OnShuttleSaleRefresh?.Invoke();
        ShuttleSaleAppraisal.OnPressed += _ => ShowShuttleAppraisal();
        ShuttleSaleSell.OnPressed += _ =>
        {
            if (_state?.ShuttleSale is not { Quote: > 0 } sale ||
                sale.Offers.FirstOrDefault(offer => offer.Id == _selectedShuttleSaleOffer) is not { } offer ||
                offer.Missing.Count != 0 || !_prototype.TryIndex<RepairShuttleSaleProfilePrototype>(offer.Profile, out var profile))
                return;

            ConfirmShuttleSale(sale, offer, Loc.GetString(profile.Name));
        };
    }

    private void UpdateShuttleSale(RepairShuttleSaleView? sale)
    {
        if (_shuttleSaleDialog != null && (sale == null || sale.Quote != _shuttleSaleDialogQuote ||
                !sale.Offers.Any(offer => offer.Id == _selectedShuttleSaleOffer)))
            CloseShuttleSaleConfirmation();

        ShuttleSaleOffers.RemoveAllChildren();
        _shuttleSaleCards.Clear();

        foreach (var offer in sale?.Offers ?? [])
        {
            if (!_prototype.TryIndex<RepairShuttleSaleProfilePrototype>(offer.Profile, out var profile))
                continue;

            var card = new ContainerButton { HorizontalExpand = true };
            var content = new BoxContainer
            {
                SeparationOverride = 8,
                Margin = new Thickness(10),
                MouseFilter = MouseFilterMode.Ignore,
            };
            content.AddChild(InterfaceIcon(profile.Icon));
            content.AddChild(new Label
            {
                Text = Loc.GetString(profile.Name),
                ClipText = true,
                HorizontalExpand = true,
                MouseFilter = MouseFilterMode.Ignore,
                VerticalAlignment = VAlignment.Center,
            });
            card.AddChild(content);
            card.OnPressed += _ =>
            {
                if (_selectedShuttleSaleOffer == offer.Id)
                    return;

                CloseShuttleSaleConfirmation();
                _selectedShuttleSaleOffer = offer.Id;
                UpdateShuttleSaleDetails(_state?.ShuttleSale);
            };
            _shuttleSaleCards.Add(offer.Id, card);
            ShuttleSaleOffers.AddChild(card);
        }

        if (_selectedShuttleSaleOffer is not { } selected || !_shuttleSaleCards.ContainsKey(selected))
            _selectedShuttleSaleOffer = _shuttleSaleCards.Count == 0 ? null : _shuttleSaleCards.Keys.First();

        UpdateShuttleSaleDetails(sale);
        UpdateShuttleAppraisal(sale);
    }

    private void UpdateShuttleSaleDetails(RepairShuttleSaleView? sale)
    {
        foreach (var (id, card) in _shuttleSaleCards)
            card.StyleBoxOverride = SurfaceStyle(accent: id == _selectedShuttleSaleOffer);

        ShuttleSaleDetails.RemoveAllChildren();
        ShuttleSaleRefresh.Disabled = sale is not { Shuttle: not null } || sale.Status == "repair-shuttle-sale-sampling";
        ShuttleSaleSell.Disabled = true;

        var status = sale?.Status ?? "repair-shuttle-sale-no-dock";
        if (sale == null || sale.Offers.FirstOrDefault(offer => offer.Id == _selectedShuttleSaleOffer) is not { } offer ||
            !_prototype.TryIndex<RepairShuttleSaleProfilePrototype>(offer.Profile, out var profile))
        {
            SetShuttleSaleStatus(status);
            return;
        }

        var content = ShuttleSaleDetails;
        content.AddChild(SectionHeading(profile.Icon, Loc.GetString(profile.Name)));

        foreach (var (id, required) in profile.Equipment)
        {
            var row = new PanelContainer { HorizontalExpand = true, PanelOverride = SurfaceStyle() };
            var equipment = new BoxContainer { Margin = new Thickness(8, 4), SeparationOverride = 8, MinHeight = 32 };
            row.AddChild(equipment);

            var name = id.Id;
            if (_prototype.TryIndex(id, out var prototype))
            {
                name = prototype.Name;
                equipment.AddChild(CreatePrototypeIcon(prototype, 32));
            }
            var label = new RichTextLabel { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
            label.SetMessage(name);
            equipment.AddChild(label);

            var missing = offer.Missing.GetValueOrDefault(id.Id);
            var inspected = sale.Price > 0;
            equipment.AddChild(new Label
            {
                Text = inspected
                    ? Loc.GetString("repair-shuttle-sale-equipment", ("count", required - missing), ("required", required))
                    : Loc.GetString("repair-shuttle-sale-equipment-required", ("required", required)),
                FontColorOverride = inspected ? (missing > 0 ? ShuttleSaleError : Amber) : Muted,
                VerticalAlignment = VAlignment.Center,
            });
            content.AddChild(row);
        }

        if (sale.Shuttle is { } shuttle && sale.Price > 0)
        {
            var appraisal = new RichTextLabel { HorizontalExpand = true };
            appraisal.SetMessage(Loc.GetString("repair-shuttle-sale-quote", ("shuttle", shuttle), ("points", sale.Price),
                ("reputation", RepairShuttleSaleRules.ReputationReward)), Amber);
            content.AddChild(appraisal);
        }

        if (sale.Quote > 0 && offer.Missing.Count > 0)
            status = "repair-shuttle-sale-missing-equipment";
        SetShuttleSaleStatus(status);
        ShuttleSaleSell.Disabled = sale.Quote == 0 || offer.Missing.Count != 0;
    }

    private void SetShuttleSaleStatus(string status)
    {
        var color = status switch
        {
            "repair-shuttle-sale-no-dock" or "repair-shuttle-sale-refresh-needed" or "repair-shuttle-sale-sampling" => Muted,
            "repair-shuttle-sale-ready" => Amber,
            _ => ShuttleSaleError,
        };
        ShuttleSaleStatus.SetMessage(Loc.GetString(status), color);
    }

    private void CloseShuttleSaleConfirmation()
    {
        var dialog = _shuttleSaleDialog;
        _shuttleSaleDialog = null;
        dialog?.Dispose();
    }

    private void ShowShuttleAppraisal()
    {
        CloseShuttleAppraisal();
        var dialog = new FancyWindow
        {
            Title = Loc.GetString("repair-shuttle-sale-appraisal"),
            SetSize = new Vector2(620, 480),
            MinSize = new Vector2(420, 300),
        };
        _shuttleAppraisalDialog = dialog;
        dialog.OnClose += CloseShuttleAppraisal;

        var layout = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Margin = new Thickness(12),
        };
        dialog.ContentsContainer.AddChild(layout);

        var scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true };
        _shuttleAppraisalRows = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            HorizontalExpand = true,
        };
        scroll.AddChild(_shuttleAppraisalRows);
        layout.AddChild(scroll);
        UpdateShuttleAppraisal(_state?.ShuttleSale, force: true);
        dialog.OpenCentered();
    }

    private void UpdateShuttleAppraisal(RepairShuttleSaleView? sale, bool force = false)
    {
        var rows = _shuttleAppraisalRows;
        if (rows == null)
            return;

        var appraisal = sale?.Appraisal;
        if (!force && (_displayedAppraisal ?? []).SequenceEqual(appraisal ?? []))
            return;

        _displayedAppraisal = appraisal;
        rows.RemoveAllChildren();
        if (sale == null || appraisal is not { Length: > 0 })
        {
            var hint = new RichTextLabel { HorizontalExpand = true };
            hint.SetMessage(Loc.GetString("repair-shuttle-sale-appraisal-empty"), Muted);
            rows.AddChild(hint);
            return;
        }

        var total = new Label
        {
            Text = Loc.GetString("repair-shuttle-sale-appraisal-total", ("points", sale.Price)),
            FontColorOverride = Amber,
        };
        rows.AddChild(total);

        foreach (var entry in appraisal)
        {
            var name = entry.PrototypeId;
            if (entry.Tile && entry.PrototypeId == RepairValueCatalog.StandardFloor.Id)
                name = Loc.GetString("repair-shuttle-sale-appraisal-floor");
            else if (entry.Tile && _tileDefinitions.TryGetDefinition(entry.PrototypeId, out var definition) &&
                     definition is ContentTileDefinition tile && !string.IsNullOrEmpty(tile.Name))
                name = Loc.GetString(tile.Name);
            else if (!entry.Tile && _prototype.TryIndex<EntityPrototype>(entry.PrototypeId, out var prototype))
                name = prototype.Name;

            var panel = new PanelContainer { PanelOverride = SurfaceStyle(), HorizontalExpand = true };
            var row = new BoxContainer { Margin = new Thickness(8, 4), SeparationOverride = 10 };
            var label = new RichTextLabel { HorizontalExpand = true, VerticalAlignment = VAlignment.Center, ToolTip = entry.PrototypeId };
            label.SetMessage(name);
            row.AddChild(label);
            row.AddChild(new Label
            {
                Text = Loc.GetString("repair-shuttle-sale-appraisal-line", ("count", entry.Count), ("value", entry.UnitValue),
                    ("total", (long) entry.Count * entry.UnitValue)),
                FontColorOverride = Amber,
                VerticalAlignment = VAlignment.Center,
            });
            panel.AddChild(row);
            rows.AddChild(panel);
        }
    }

    private void CloseShuttleAppraisal()
    {
        var dialog = _shuttleAppraisalDialog;
        _shuttleAppraisalDialog = null;
        _shuttleAppraisalRows = null;
        _displayedAppraisal = null;
        dialog?.Dispose();
    }

    private void ConfirmShuttleSale(RepairShuttleSaleView sale, RepairShuttleSaleOffer offer, string title)
    {
        CloseShuttleSaleConfirmation();
        var dialog = new FancyWindow { Title = Loc.GetString("repair-shuttle-sale-sell") };
        _shuttleSaleDialog = dialog;
        _shuttleSaleDialogQuote = sale.Quote;
        var content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 10,
            Margin = new Thickness(14),
        };
        content.AddChild(new Label { Text = title });
        content.AddChild(new Label
        {
            Text = Loc.GetString("repair-shuttle-sale-confirm-text",
                ("shuttle", sale.Shuttle ?? string.Empty), ("points", sale.Price), ("reputation", RepairShuttleSaleRules.ReputationReward)),
        });
        var confirm = new Button { Text = Loc.GetString("repair-shuttle-sale-confirm") };
        confirm.OnPressed += _ =>
        {
            CloseShuttleSaleConfirmation();
            OnShuttleSaleConfirm?.Invoke(new RepairShuttleSaleConfirmMessage(sale.Quote, offer.Id));
        };
        content.AddChild(confirm);
        dialog.ContentsContainer.AddChild(content);
        dialog.OnClose += CloseShuttleSaleConfirmation;
        dialog.OpenCentered();
    }
}
