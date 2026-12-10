// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Linq;
using Content.Client.UserInterface.Controls;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.DeadSpace._Soyuz.RepairOrders;

public sealed partial class RepairOrderWindow
{
    private const int ShuttleSaleTab = 4;
    private readonly Dictionary<int, ContainerButton> _shuttleSaleCards = new();
    private int? _selectedShuttleSaleOffer;
    private FancyWindow? _shuttleSaleDialog;
    private int _shuttleSaleDialogQuote;
    public event Action? OnShuttleSaleRefresh;
    public event Action<RepairShuttleSaleConfirmMessage>? OnShuttleSaleConfirm;

    private void InitializeShuttleSale()
    {
        ShuttleSaleRefresh.OnPressed += _ => OnShuttleSaleRefresh?.Invoke();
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
            ShuttleSaleStatus.SetMessage(Loc.GetString(status), Muted);
            return;
        }

        var content = ShuttleSaleDetails;
        content.AddChild(SectionHeading(profile.Icon, Loc.GetString(profile.Name)));
        var description = new RichTextLabel { HorizontalExpand = true };
        description.SetMessage(Loc.GetString("repair-shuttle-sale-requirements"), Muted);
        content.AddChild(description);

        foreach (var (id, required) in profile.Equipment)
        {
            var name = _prototype.TryIndex(id, out var prototype) ? prototype.Name : id.Id;
            var missing = offer.Missing.GetValueOrDefault(id.Id);
            var equipment = new RichTextLabel { HorizontalExpand = true };
            if (sale.Price > 0)
                equipment.SetMessage(Loc.GetString("repair-shuttle-sale-equipment", ("item", name),
                    ("count", required - missing), ("required", required)), missing > 0 ? Muted : Amber);
            else
                equipment.SetMessage(Loc.GetString("repair-shuttle-sale-equipment-required", ("item", name), ("required", required)));
            content.AddChild(equipment);
        }

        if (sale.Shuttle is { } shuttle && sale.Price > 0)
        {
            var appraisal = new RichTextLabel { HorizontalExpand = true };
            appraisal.SetMessage(Loc.GetString("repair-shuttle-sale-quote", ("shuttle", shuttle), ("points", sale.Price)), Amber);
            content.AddChild(appraisal);
        }

        if (sale.Quote > 0 && offer.Missing.Count > 0)
            status = "repair-shuttle-sale-missing-equipment";
        ShuttleSaleStatus.SetMessage(Loc.GetString(status), Muted);
        ShuttleSaleSell.Disabled = sale.Quote == 0 || offer.Missing.Count != 0;
    }

    private void CloseShuttleSaleConfirmation()
    {
        var dialog = _shuttleSaleDialog;
        _shuttleSaleDialog = null;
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
                ("shuttle", sale.Shuttle ?? string.Empty), ("points", sale.Price)),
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
