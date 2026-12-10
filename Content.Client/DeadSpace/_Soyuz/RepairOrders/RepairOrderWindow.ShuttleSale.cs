// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Client.UserInterface.Controls;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.DeadSpace._Soyuz.RepairOrders;

public sealed partial class RepairOrderWindow
{
    private const int ShuttleSaleTab = 4;
    private FancyWindow? _shuttleSaleDialog;
    private int _shuttleSaleDialogQuote;
    public event Action? OnShuttleSaleRefresh;
    public event Action<RepairShuttleSaleConfirmMessage>? OnShuttleSaleConfirm;

    private void UpdateShuttleSale(RepairShuttleSaleView? sale)
    {
        if (_shuttleSaleDialog != null && sale?.Quote != _shuttleSaleDialogQuote)
        {
            _shuttleSaleDialog.Dispose();
            _shuttleSaleDialog = null;
        }

        ShuttleSaleOffers.RemoveAllChildren();
        ShuttleSaleTitle.Text = sale != null && sale.Shuttle is { } shuttle
            ? Loc.GetString("repair-shuttle-sale-quote", ("shuttle", shuttle), ("points", sale.Price))
            : Loc.GetString("repair-shuttle-sale-tab");
        ShuttleSaleStatus.Text = Loc.GetString(sale?.Status ?? "repair-shuttle-sale-no-dock");
        ShuttleSaleRefresh.Disabled = sale?.Status == "repair-shuttle-sale-sampling";
        if (sale == null)
            return;

        foreach (var offer in sale.Offers)
        {
            if (!_prototype.TryIndex<RepairShuttleSaleProfilePrototype>(offer.Profile, out var profile))
                continue;
            var title = Loc.GetString(profile.Name);
            var content = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Vertical,
                SeparationOverride = 6,
                Margin = new Thickness(10),
            };
            content.AddChild(SectionHeading(profile.Icon, title));
            foreach (var (id, required) in profile.Equipment)
            {
                var name = _prototype.TryIndex(id, out var prototype) ? prototype.Name : id.Id;
                var missing = offer.Missing.GetValueOrDefault(id.Id);
                content.AddChild(new Label
                {
                    Text = Loc.GetString("repair-shuttle-sale-equipment", ("item", name),
                        ("count", required - missing), ("required", required)),
                });
            }
            var button = new Button
            {
                Text = Loc.GetString("repair-shuttle-sale-sell"),
                Disabled = sale.Quote == 0 || offer.Missing.Count != 0,
            };
            button.OnPressed += _ => ConfirmShuttleSale(sale, offer, title);
            content.AddChild(button);
            var panel = new PanelContainer { PanelOverride = SurfaceStyle() };
            panel.AddChild(content);
            ShuttleSaleOffers.AddChild(panel);
        }
    }

    private void ConfirmShuttleSale(RepairShuttleSaleView sale, RepairShuttleSaleOffer offer, string title)
    {
        _shuttleSaleDialog?.Dispose();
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
            dialog.Close();
            OnShuttleSaleConfirm?.Invoke(new RepairShuttleSaleConfirmMessage(sale.Quote, offer.Id));
        };
        content.AddChild(confirm);
        dialog.ContentsContainer.AddChild(content);
        dialog.OpenCentered();
    }
}
