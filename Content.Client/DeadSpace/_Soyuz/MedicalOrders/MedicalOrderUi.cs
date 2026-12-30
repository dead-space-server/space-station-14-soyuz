// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DeadSpace._Soyuz.MedicalOrders;
using Content.Shared.DeadSpace.Body.Limbs;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.DeadSpace._Soyuz.MedicalOrders;

public sealed class MedicalOrderBoundUserInterface : BoundUserInterface
{
    private MedicalOrderWindow? _window;

    public MedicalOrderBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey) { }

    protected override void Open()
    {
        base.Open();
        _window = new MedicalOrderWindow();
        _window.OnRequest += request => SendMessage(request);
        _window.OnBeakerSlot += () => SendMessage(new ItemSlotButtonPressedEvent("beakerSlot"));
        _window.OnClose += Close;
        _window.OpenCentered();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is MedicalOrderUiState medical)
            _window?.UpdateState(medical);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is MedicalOrderResultMessage result)
            _window?.ShowResult(result);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _window?.Close();
            _window?.Dispose();
        }
    }
}

public sealed partial class MedicalOrderWindow : FancyWindow
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly Label _header;
    private readonly Label _heading;
    private readonly Label _shopProgressLabel;
    private readonly ProgressBar _shopProgress;
    private readonly Label _timer;
    private readonly Label _notice;
    private readonly Label _cartSummary;
    private readonly BoxContainer _cartLines;
    private readonly Button _checkout;
    private readonly BoxContainer _offers;
    private readonly BoxContainer _active;
    private readonly BoxContainer _completed;
    private readonly BoxContainer _shop;
    private readonly TabContainer _tabs;
    private readonly BoxContainer _offersPage;
    private readonly BoxContainer _activePage;
    private readonly BoxContainer _shopPage;
    private readonly BoxContainer _marketPage;
    private readonly BoxContainer _market;
    private readonly BoxContainer _reagentDetails;
    private readonly ScrollContainer _reagentDetailsScroll;
    private readonly LineEdit _marketSearch;
    private readonly Label _marketBeaker;
    private readonly RichTextLabel _marketSummary;
    private readonly RichTextLabel _marketRejected;
    private readonly RichTextLabel _marketLast;
    private readonly Button _marketBeakerButton;
    private readonly Button _marketSell;
    private readonly TextureRect _serviceIcon;
    private readonly Dictionary<string, int> _cart = new();
    private MedicalOrderUiState? _state;
    private string? _pendingPurchase;

    public event Action<MedicalOrderRequestMessage>? OnRequest;
    public event Action? OnBeakerSlot;

    public MedicalOrderWindow()
    {
        IoCManager.InjectDependencies(this);
        _prototypes.PrototypesReloaded += OnPrototypesReloaded;
        Title = Loc.GetString("medical-orders-window-title");
        MinSize = new Vector2(960, 560);
        SetSize = new Vector2(1120, 720);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            SeparationOverride = 8,
            Margin = new Thickness(10),
        };

        var overview = Surface();
        var overviewRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Margin = new Thickness(10, 8),
            SeparationOverride = 12,
        };
        _serviceIcon = InterfaceIcon("service", 48);
        overviewRow.AddChild(_serviceIcon);
        var overviewText = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 3,
        };
        _heading = ThemeLabel(Loc.GetString("medical-orders-window-title"));
        _heading.StyleClasses.Add("LabelHeading");
        _heading.ClipText = true;
        overviewText.AddChild(_heading);
        _header = ThemeLabel(string.Empty, muted: true);
        _header.ClipText = true;
        overviewText.AddChild(_header);
        overviewRow.AddChild(overviewText);
        _timer = ThemeLabel(string.Empty);
        _timer.VerticalAlignment = VAlignment.Center;
        overviewRow.AddChild(_timer);
        overview.AddChild(overviewRow);
        root.AddChild(overview);

        _notice = new Label { Visible = false, Margin = new Thickness(4, 0) };
        root.AddChild(_notice);

        _tabs = new TabContainer { HorizontalExpand = true, VerticalExpand = true, TabsVisible = false };
        _tabs.PanelStyleBoxOverride = new StyleBoxFlat { BackgroundColor = Color.Transparent };
        _offersPage = Page(_tabs, "medical-orders-offers");
        var offersScroll = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            HScrollEnabled = false,
        };
        var offersContent = Column();
        _offers = Section(offersContent, "medical-orders-offers");
        offersScroll.AddChild(offersContent);
        _offersPage.AddChild(offersScroll);

        _activePage = Page(_tabs, "medical-orders-active");
        var activeScroll = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            HScrollEnabled = false,
        };
        var activeContent = Column();
        _active = Section(activeContent, "medical-orders-active");
        _completed = Section(activeContent, "medical-orders-completed");
        activeScroll.AddChild(activeContent);
        _activePage.AddChild(activeScroll);

        _shopPage = Page(_tabs, "medical-orders-shop");
        var progressPanel = Surface();
        var progressContent = Column();
        progressContent.Margin = new Thickness(10, 8);
        progressContent.AddChild(SectionHeading("supplies", "medical-orders-shop-level-heading"));
        _shopProgressLabel = ThemeLabel(string.Empty, muted: true);
        progressContent.AddChild(_shopProgressLabel);
        _shopProgress = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 1,
            MinHeight = 14,
            HorizontalExpand = true,
        };
        progressContent.AddChild(_shopProgress);
        progressPanel.AddChild(progressContent);
        _shopPage.AddChild(progressPanel);

        var shopScroll = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            HScrollEnabled = false,
            SizeFlagsStretchRatio = 3,
        };
        var shopContent = Column();
        _shop = Section(shopContent, "medical-orders-catalog-heading");
        shopScroll.AddChild(shopContent);
        var shopBody = new BoxContainer { HorizontalExpand = true, VerticalExpand = true, SeparationOverride = 12 };
        shopBody.AddChild(shopScroll);
        _shopPage.AddChild(shopBody);

        var cartPanel = Surface();
        cartPanel.MinWidth = 300;
        cartPanel.SizeFlagsStretchRatio = 2;
        var cartContent = Column();
        cartContent.Margin = new Thickness(10, 8);
        cartContent.AddChild(SectionHeading("supplies", "medical-orders-cart-heading"));
        _cartLines = Column();
        var cartScroll = new ScrollContainer
        {
            HorizontalExpand = true,
            HScrollEnabled = false,
            VerticalExpand = true,
        };
        cartScroll.AddChild(_cartLines);
        cartContent.AddChild(cartScroll);
        _cartSummary = ThemeLabel(string.Empty);
        cartContent.AddChild(_cartSummary);
        _checkout = new Button { Text = Loc.GetString("medical-orders-checkout"), HorizontalExpand = true, MinHeight = 38 };
        _checkout.OnPressed += _ => SubmitCart();
        cartContent.AddChild(_checkout);
        cartPanel.AddChild(cartContent);
        shopBody.AddChild(cartPanel);

        _marketPage = Page(_tabs, "medical-orders-market-title");
        _marketPage.SetPositionInParent(2);
        _marketSearch = new LineEdit
        {
            PlaceHolder = Loc.GetString("medical-orders-market-search"),
            HorizontalExpand = true,
        };
        var marketBody = new BoxContainer { HorizontalExpand = true, VerticalExpand = true, SeparationOverride = 12 };
        _marketPage.AddChild(marketBody);
        var marketPanel = Surface();
        marketPanel.VerticalExpand = true;
        marketPanel.SizeFlagsStretchRatio = 3;
        var marketContent = Column();
        marketContent.Margin = new Thickness(8);
        marketContent.AddChild(SectionHeading("quotes", "medical-orders-market-live-prices"));
        marketContent.AddChild(_marketSearch);
        var marketScroll = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            HScrollEnabled = false,
        };
        _market = Column();
        _market.SeparationOverride = 2;
        var marketTable = Column();
        marketTable.AddChild(MarketRow(new[] { "reagent", "price", "reputation", "volume" }
            .Select(heading => Loc.GetString($"medical-orders-market-column-{heading}")).ToArray(), true));
        marketTable.AddChild(_market);
        marketScroll.AddChild(marketTable);
        marketContent.AddChild(marketScroll);
        marketPanel.AddChild(marketContent);
        marketBody.AddChild(marketPanel);
        var marketSidebar = Column();
        marketSidebar.VerticalExpand = true;
        marketSidebar.SizeFlagsStretchRatio = 2;
        marketSidebar.MinWidth = 300;
        marketBody.AddChild(marketSidebar);
        var salePanel = Surface();
        var saleContent = Column();
        saleContent.Margin = new Thickness(10, 8);
        saleContent.AddChild(SectionHeading("beaker", "medical-orders-sale-heading"));
        var beakerRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 8,
        };
        _marketBeaker = ThemeLabel(string.Empty, muted: true);
        _marketBeaker.ClipText = true;
        _marketBeaker.VerticalAlignment = VAlignment.Center;
        beakerRow.AddChild(_marketBeaker);
        _marketBeakerButton = new Button();
        _marketBeakerButton.OnPressed += _ => OnBeakerSlot?.Invoke();
        beakerRow.AddChild(_marketBeakerButton);
        saleContent.AddChild(beakerRow);
        _marketSummary = new RichTextLabel { HorizontalExpand = true };
        saleContent.AddChild(_marketSummary);
        _marketRejected = new RichTextLabel { HorizontalExpand = true };
        saleContent.AddChild(_marketRejected);
        _marketLast = new RichTextLabel { HorizontalExpand = true };
        saleContent.AddChild(_marketLast);
        _marketSell = new Button
        {
            Text = Loc.GetString("medical-orders-market-sell"),
            HorizontalExpand = true,
            MinHeight = 44,
        };
        _marketSell.OnPressed += _ => OnRequest?.Invoke(
            new MedicalOrderRequestMessage(MedicalOrderAction.SellReagents));
        saleContent.AddChild(_marketSell);
        salePanel.AddChild(saleContent);
        marketSidebar.AddChild(salePanel);
        var detailsPanel = Surface();
        detailsPanel.VerticalExpand = true;
        var detailsContent = Column();
        detailsContent.Margin = new Thickness(10, 8);
        detailsContent.AddChild(SectionHeading("beaker", "medical-orders-reagent-heading"));
        var detailsScroll = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            HScrollEnabled = false,
        };
        _reagentDetailsScroll = detailsScroll;
        _reagentDetails = Column();
        detailsScroll.AddChild(_reagentDetails);
        detailsContent.AddChild(detailsScroll);
        detailsPanel.AddChild(detailsContent);
        marketSidebar.AddChild(detailsPanel);
        _marketSearch.OnTextChanged += _ => RebuildMarket();

        InitializeSpecialContracts();
        InitializeMarketNews();

        InitializePresentation(root);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (_state is not { } state)
            return;
        _state = null;
        _marketInitialized = false;
        _reagentDetailsInitialized = false;
        _displayedNews = null;
        UpdateState(state);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _prototypes.PrototypesReloaded -= OnPrototypesReloaded;
        base.Dispose(disposing);
    }

    private static BoxContainer Page(TabContainer tabs, string title)
    {
        var page = Column();
        page.VerticalExpand = true;
        TabContainer.SetTabTitle(page, Loc.GetString(title));
        tabs.AddChild(page);
        return page;
    }

    private static BoxContainer Column() => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
        SeparationOverride = 7,
    };

    private BoxContainer Section(BoxContainer parent, string title)
    {
        var panel = Surface();
        var content = Column();
        content.Margin = new Thickness(10, 8);
        content.AddChild(SectionHeading(title == "medical-orders-completed" ? "history" :
            title == "medical-orders-active" ? "patient" : title == "medical-orders-catalog-heading" ? "supplies" : "orders", title));
        var body = Column();
        content.AddChild(body);
        panel.AddChild(content);
        parent.AddChild(panel);
        return body;
    }

    public void UpdateState(MedicalOrderUiState state)
    {
        var previous = _state;
        var kindChanged = previous == null || previous.Kind != state.Kind;
        if (_state != null && _state.Kind != state.Kind)
            _cart.Clear();
        _state = state;
        if (kindChanged)
            ApplyPresentation();
        foreach (var id in _cart.Keys.ToArray())
        {
            var item = state.Shop.FirstOrDefault(i => i.ID == id && !i.Classified &&
                i.MinimumShopLevel <= state.ShopLevel);
            if (item == null)
                _cart.Remove(id);
            else
                _cart[id] = Math.Min(_cart[id], item.MaxCount);
        }
        Title = Loc.GetString(state.Kind == MedicalOrderMachineKind.Reagent
            ? "medical-orders-market-window-title" : "medical-orders-window-title");
        _heading.Text = Loc.GetString(state.Kind switch
        {
            MedicalOrderMachineKind.Reagent => "medical-orders-exchange-heading",
            MedicalOrderMachineKind.PatientSender => "medical-orders-evacuation-heading",
            _ => "medical-orders-dispatch-heading",
        });
        _heading.ToolTip = _heading.Text;
        TabContainer.SetTabVisible(_offersPage, state.Kind == MedicalOrderMachineKind.PatientReceiver);
        TabContainer.SetTabVisible(_activePage, state.Kind != MedicalOrderMachineKind.Reagent);
        TabContainer.SetTabVisible(_shopPage, state.Kind != MedicalOrderMachineKind.PatientReceiver);
        TabContainer.SetTabVisible(_marketPage, state.Kind == MedicalOrderMachineKind.Reagent);
        TabContainer.SetTabVisible(_newsPage, state.Kind == MedicalOrderMachineKind.Reagent);
        if (kindChanged)
            _tabs.CurrentTab = state.Kind switch
            {
                MedicalOrderMachineKind.Reagent => 2,
                MedicalOrderMachineKind.PatientSender => 1,
                _ => 0,
            };
        UpdateNavigation();
        _header.Text = Loc.GetString("medical-orders-economy",
            ("points", state.Points), ("reputation", state.Reputation),
            ("level", state.ShopLevel));
        _header.ToolTip = _header.Text;
        if (state.NextShopLevelThreshold is { } next)
        {
            _shopProgress.Visible = true;
            _shopProgress.Value = next <= 0 ? 0f : Math.Clamp((float) state.Reputation / next, 0f, 1f);
            _shopProgressLabel.Text = Loc.GetString("medical-orders-next-level",
                ("reputation", state.Reputation), ("required", next));
        }
        else
        {
            _shopProgress.Visible = true;
            _shopProgress.Value = 1f;
            _shopProgressLabel.Text = Loc.GetString("medical-orders-max-level");
        }

        if (previous == null || !SamePatients(previous, state))
        {
            _offers.DisposeAllChildren();
            _active.DisposeAllChildren();
            _completed.DisposeAllChildren();

            if (state.Kind == MedicalOrderMachineKind.PatientSender)
                _active.AddChild(Info(Loc.GetString("medical-orders-sender-instructions")));
            else if (state.Offers.Length == 0)
                _offers.AddChild(Info(Loc.GetString("medical-orders-none")));
            else
            {
                foreach (var offer in state.Offers)
                {
                    var content = OrderCard(_offers, offer, state.Kind);
                    var id = offer.RuntimeId;
                    var button = new Button
                    {
                        Text = Loc.GetString("medical-orders-accept"),
                        Disabled = state.Active != null || state.SpecialActive != null,
                        HorizontalExpand = true,
                        MinHeight = 34,
                    };
                    button.OnPressed += _ => OnRequest?.Invoke(new MedicalOrderRequestMessage(MedicalOrderAction.Accept, id));
                    content.AddChild(button);
                }
            }

            if (state.Active is { } active)
            {
                var content = OrderCard(_active, active, state.Kind);
                content.AddChild(new Label
                {
                    Text = Loc.GetString("medical-orders-score", ("score", active.CurrentScore),
                        ("max", active.MaximumScore)),
                    FontColorOverride = Accent,
                });

                if (state.Kind != MedicalOrderMachineKind.Reagent &&
                    state.PatientInitialDamage is { } initial && state.PatientCurrentDamage is { } current)
                {
                    content.AddChild(WrappedText(Loc.GetString("medical-orders-patient-health", ("initial", initial),
                        ("current", current), ("threshold", state.PatientCompletionThreshold))));
                    content.AddChild(new ProgressBar
                    {
                        MinValue = 0f,
                        MaxValue = 1f,
                        Value = initial <= 0 ? 0f : Math.Clamp(1f - current / initial, 0f, 1f),
                        HorizontalExpand = true,
                        MinHeight = 12f,
                        BackgroundStyleBoxOverride = new StyleBoxFlat { BackgroundColor = Color.FromHex("#1B3036") },
                        ForegroundStyleBoxOverride = new StyleBoxFlat { BackgroundColor = Accent },
                    });
                    if (state.Kind == MedicalOrderMachineKind.PatientSender)
                    {
                        content.AddChild(new Label
                        {
                            Text = Loc.GetString(state.PatientInserted
                                ? "medical-orders-patient-inserted" : "medical-orders-patient-not-inserted"),
                            FontColorOverride = state.PatientInserted ? Accent : Warning,
                        });
                        content.AddChild(new Label
                        {
                            Text = Loc.GetString("medical-orders-patient-state",
                                ("alive", Loc.GetString(state.PatientAlive
                                    ? "medical-orders-yes" : "medical-orders-no")),
                                ("critical", Loc.GetString(state.PatientCritical
                                    ? "medical-orders-yes" : "medical-orders-no"))),
                            FontColorOverride = Ink,
                        });
                    }
                }

                if (state.Kind != MedicalOrderMachineKind.PatientReceiver)
                {
                    var complete = new Button
                    {
                        Text = Loc.GetString("medical-orders-complete"),
                        HorizontalExpand = true,
                    };
                    complete.OnPressed += _ => OnRequest?.Invoke(
                        new MedicalOrderRequestMessage(MedicalOrderAction.Complete, active.RuntimeId));
                    content.AddChild(complete);
                }
                else
                    content.AddChild(Info(Loc.GetString("medical-orders-receiver-instructions")));
            }
            else
                _active.AddChild(Info(Loc.GetString("medical-orders-none")));

            if (state.LastCompleted is { } completed)
                _completed.AddChild(Info(
                    Loc.GetString("medical-orders-last-result", ("title", Loc.GetString(completed.Title)),
                        ("score", completed.CurrentScore), ("points", state.LastAwardedPoints),
                        ("reputation", state.LastAwardedReputation),
                        ("status", Loc.GetString(state.LastPatientLost
                            ? "medical-orders-patient-lost"
                            : state.LastExpired ? "medical-orders-expired" : "medical-orders-complete-status")))));
            else
                _completed.AddChild(Info(Loc.GetString("medical-orders-none")));
        }

        RebuildMarket();
        UpdateMarketNews();
        if (previous == null || !SameSpecials(previous, state))
            RebuildSpecialContracts();
        // Market quotes refresh every second; keep unchanged shop buttons and the cart in place.
        if (kindChanged || previous == null || previous.ShopLevel != state.ShopLevel ||
            !previous.Shop.Select(i => (i.ID, i.Entity, i.Cost, i.MaxCount, i.MinimumShopLevel, i.Classified))
                .SequenceEqual(state.Shop.Select(i =>
                    (i.ID, i.Entity, i.Cost, i.MaxCount, i.MinimumShopLevel, i.Classified))))
            RebuildShop();
        else
            UpdateCart(rebuildLines: false);
        UpdateTimer();
    }

    private static bool SameLines(MedicalOrderLineView[] a, MedicalOrderLineView[] b)
        => a.Select(l => (l.ID, l.Required, l.Submitted, l.PointsPerUnit))
            .SequenceEqual(b.Select(l => (l.ID, l.Required, l.Submitted, l.PointsPerUnit)));

    private static bool SameOrder(MedicalOrderView? a, MedicalOrderView? b)
        => ReferenceEquals(a, b) || a != null && b != null &&
            a.InjuredLimb == b.InjuredLimb && a.Injuries == b.Injuries &&
            (a.RuntimeId, a.Title, a.MaximumScore, a.CurrentScore, a.Difficulty, a.ReputationReward, a.TimeLimit, a.Deadline) ==
            (b.RuntimeId, b.Title, b.MaximumScore, b.CurrentScore, b.Difficulty, b.ReputationReward, b.TimeLimit, b.Deadline) &&
            SameLines(a.Lines, b.Lines);

    private static bool SamePatients(MedicalOrderUiState a, MedicalOrderUiState b)
        => a.Offers.Length == b.Offers.Length && a.Offers.Zip(b.Offers).All(p => SameOrder(p.First, p.Second)) &&
            SameOrder(a.Active, b.Active) && SameOrder(a.LastCompleted, b.LastCompleted) &&
            (a.Kind, a.SpecialActive?.RuntimeId, a.LastAwardedPoints, a.LastAwardedReputation, a.LastExpired, a.LastPatientLost,
                a.PatientInitialDamage, a.PatientCurrentDamage, a.PatientCompletionThreshold,
                a.PatientInserted, a.PatientAlive, a.PatientCritical) ==
            (b.Kind, b.SpecialActive?.RuntimeId, b.LastAwardedPoints, b.LastAwardedReputation, b.LastExpired, b.LastPatientLost,
                b.PatientInitialDamage, b.PatientCurrentDamage, b.PatientCompletionThreshold,
                b.PatientInserted, b.PatientAlive, b.PatientCritical);

    private static bool SameSpecial(MedicalSpecialContractView? a, MedicalSpecialContractView? b)
        => ReferenceEquals(a, b) || a != null && b != null &&
            (a.RuntimeId, a.Difficulty, a.Title, a.Description, a.Site, a.TimeLimit, a.Deadline,
                a.MaximumPoints, a.Reputation, a.PenaltyPercent, a.CanIssue) ==
            (b.RuntimeId, b.Difficulty, b.Title, b.Description, b.Site, b.TimeLimit, b.Deadline,
                b.MaximumPoints, b.Reputation, b.PenaltyPercent, b.CanIssue) &&
            SameLines(a.Reagents, b.Reagents) && a.Patients.Length == b.Patients.Length &&
            a.Patients.Zip(b.Patients).All(p => SameOrder(p.First.Order, p.Second.Order) &&
                (p.First.Status, p.First.CurrentDamage, p.First.CanSubmit, p.First.Name) ==
                (p.Second.Status, p.Second.CurrentDamage, p.Second.CanSubmit, p.Second.Name));

    private static bool SameSpecials(MedicalOrderUiState a, MedicalOrderUiState b)
        => a.Kind == b.Kind && a.Active?.RuntimeId == b.Active?.RuntimeId &&
            a.ReagentBeakerName == b.ReagentBeakerName &&
            a.SpecialOffers.Length == b.SpecialOffers.Length &&
            a.SpecialOffers.Zip(b.SpecialOffers).All(p => SameSpecial(p.First, p.Second)) &&
            SameSpecial(a.SpecialActive, b.SpecialActive) &&
            (a.LastSpecial?.Title, a.LastSpecial?.Site, a.LastSpecial?.Expired, a.LastSpecial?.Points, a.LastSpecial?.Reputation) ==
            (b.LastSpecial?.Title, b.LastSpecial?.Site, b.LastSpecial?.Expired, b.LastSpecial?.Points, b.LastSpecial?.Reputation) &&
            a.Market.Select(r => (r.Reagent, r.Available > 0))
                .SequenceEqual(b.Market.Select(r => (r.Reagent, r.Available > 0)));

    private RichTextLabel Info(string value)
    {
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(value, Muted);
        return label;
    }

    private void AddLimbReport(BoxContainer content, MedicalOrderView order)
    {
        if (order.InjuredLimb is not { } zone || !LimbDollLayout.TryPart(zone, out var part))
            return;

        var injuries = new List<string>();
        void Add(MedicalLimbInjury injury, string key)
        {
            if ((order.Injuries & injury) != 0)
                injuries.Add(Loc.GetString(key));
        }

        Add(MedicalLimbInjury.Missing, "medical-orders-limb-missing");
        Add(MedicalLimbInjury.Atrophy, "medical-orders-limb-atrophy");
        Add(MedicalLimbInjury.Bleeding, "medical-orders-limb-bleeding");
        Add(MedicalLimbInjury.Fracture, "medical-orders-limb-fracture");
        Add(MedicalLimbInjury.Crack, "medical-orders-limb-crack");
        Add(MedicalLimbInjury.Fragment, "medical-orders-limb-fragment");
        Add(MedicalLimbInjury.Wound, "medical-orders-limb-wound");
        var status = injuries.Count == 0 ? Loc.GetString("medical-orders-limb-treated") : string.Join(", ", injuries);
        content.AddChild(WrappedText(Loc.GetString("medical-orders-limb-report",
            ("limb", Loc.GetString(part.Short)), ("status", status))));
    }

    private BoxContainer OrderCard(BoxContainer parent, MedicalOrderView order, MedicalOrderMachineKind kind)
    {
        var panel = new PanelContainer
        {
            HorizontalExpand = true,
            Margin = new Thickness(0, 4),
            PanelOverride = SheetStyle(emphasis: order.Deadline != null),
        };
        var content = Column();
        content.Margin = new Thickness(8);
        var heading = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
        };
        heading.AddChild(InterfaceIcon(kind == MedicalOrderMachineKind.Reagent ? "orders" : "patient"));
        var title = WrappedText(Loc.GetString(order.Title));
        title.StyleClasses.Add("LabelHeading");
        title.VerticalAlignment = VAlignment.Center;
        heading.AddChild(title);
        content.AddChild(heading);
        content.AddChild(Info(OrderTitle(order)));
        AddLimbReport(content, order);
        foreach (var line in order.Lines)
        {
            content.AddChild(WrappedText(LineText(line, kind)));
            if (order.Deadline != null && kind == MedicalOrderMachineKind.Reagent)
                content.AddChild(new ProgressBar
                {
                    MinValue = 0f,
                    MaxValue = 1f,
                    Value = line.Required <= 0 ? 0f : Math.Clamp(line.Submitted / line.Required, 0f, 1f),
                    HorizontalExpand = true,
                    MinHeight = 10f,
                });
        }
        panel.AddChild(content);
        parent.AddChild(panel);
        return content;
    }

    private string OrderTitle(MedicalOrderView order) => Loc.GetString("medical-orders-order-title",
        ("difficulty", order.Difficulty + 1),
        ("score", order.MaximumScore), ("minutes", (int) order.TimeLimit.TotalMinutes),
        ("reputation", order.ReputationReward));

    private string LineText(MedicalOrderLineView line, MedicalOrderMachineKind kind)
    {
        var name = line.ID;
        if (kind == MedicalOrderMachineKind.Reagent &&
            _prototypes.TryIndex<ReagentPrototype>(line.ID, out var reagent))
            name = reagent.LocalizedName;
        else if (kind != MedicalOrderMachineKind.Reagent &&
                 _prototypes.TryIndex<DamageTypePrototype>(line.ID, out var damage))
            name = damage.LocalizedName;
        if (kind != MedicalOrderMachineKind.Reagent)
            return Loc.GetString("medical-orders-patient-line", ("name", name),
                ("amount", line.Required));
        return Loc.GetString("medical-orders-line", ("name", name),
            ("submitted", line.Submitted), ("required", line.Required),
            ("remaining", Math.Max(0, line.Required - line.Submitted)));
    }

    private void RebuildMarket()
    {
        if (_state == null || _state.Kind != MedicalOrderMachineKind.Reagent)
            return;

        var entries = _state.Market.Where(entry =>
        {
            var name = _prototypes.TryIndex<ReagentPrototype>(entry.Reagent, out var reagent)
                ? reagent.LocalizedName : entry.Reagent;
            return name.Contains(_marketSearch.Text, StringComparison.CurrentCultureIgnoreCase);
        }).ToArray();
        var rebuild = !_marketInitialized ||
            !_marketRows.Select(row => row.Reagent).SequenceEqual(entries.Select(entry => entry.Reagent));
        if (rebuild)
        {
            _market.DisposeAllChildren();
            _marketRows.Clear();
            _marketCells.Clear();
            _marketInitialized = true;
        }
        var visibleReagents = new List<string>();
        var index = 0;
        foreach (var entry in entries)
        {
            var name = _prototypes.TryIndex<ReagentPrototype>(entry.Reagent, out var reagent)
                ? reagent.LocalizedName : entry.Reagent;
            var values = new[]
            {
                name, entry.Price.ToString("0.#"), entry.Reputation.ToString("0.#"),
                entry.Available.ToString("0.##"),
            };
            visibleReagents.Add(entry.Reagent);
            if (!rebuild)
            {
                var cells = _marketCells[entry.Reagent];
                for (var i = 0; i < cells.Count; i++)
                {
                    cells[i].Text = values[i];
                    cells[i].ToolTip = values[i];
                    cells[i].FontColorOverride = i == 0 ? Ink : entry.Available > 0 ? Accent : Muted;
                }
                var row = _marketRows[index];
                row.Button.ToolTip = MarketTooltip(entry, name);
                _marketRows[index] = (entry.Reagent, row.Button, entry.Available > 0, index);
                index++;
                continue;
            }
            var panel = new ContainerButton
            {
                HorizontalExpand = true,
                StyleBoxOverride = MarketRowStyle(entry.Reagent == _selectedReagent, entry.Available > 0, index),
                ToolTip = MarketTooltip(entry, name),
            };
            var labels = new List<Label>();
            panel.AddChild(MarketRow(values, false, reagent?.SubstanceColor, entry.Available > 0, labels));
            var reagentId = entry.Reagent;
            panel.OnPressed += _ => SelectReagent(reagentId);
            _marketRows.Add((reagentId, panel, entry.Available > 0, index));
            _marketCells.Add(reagentId, labels);
            _market.AddChild(panel);
            index++;
        }
        if (rebuild && index == 0)
            _market.AddChild(Info(Loc.GetString("medical-orders-none")));
        SelectReagent(_selectedReagent != null && visibleReagents.Contains(_selectedReagent)
            ? _selectedReagent : visibleReagents.FirstOrDefault());

        _marketBeaker.Text = _state.ReagentBeakerName is { } beakerName
            ? Loc.GetString("medical-orders-beaker-inserted", ("name", beakerName))
            : Loc.GetString("medical-orders-beaker-empty");
        _marketBeaker.ToolTip = _marketBeaker.Text;
        _marketBeakerButton.Text = Loc.GetString(_state.ReagentBeakerName == null
            ? "medical-orders-insert-beaker" : "medical-orders-eject-beaker");
        _marketSummary.SetMessage(Loc.GetString("medical-orders-market-preview",
            ("volume", _state.MarketAcceptedVolume.ToString("0.##")),
            ("points", _state.MarketPreviewPoints), ("reputation", _state.MarketPreviewReputation)), Accent);
        _marketRejected.Visible = _state.MarketRejectedVolume > 0;
        _marketRejected.SetMessage(Loc.GetString("medical-orders-market-rejected",
            ("volume", _state.MarketRejectedVolume.ToString("0.##"))), Warning);
        _marketLast.Visible = _state.LastMarketPoints > 0 || _state.LastMarketReputation > 0;
        _marketLast.SetMessage(Loc.GetString("medical-orders-market-last-sale",
            ("points", _state.LastMarketPoints), ("reputation", _state.LastMarketReputation)), Muted);
        _marketSell.Disabled = _state.MarketAcceptedVolume <= 0;
    }

    private BoxContainer MarketRow(string[] values, bool heading, Color? reagentColor = null,
        bool supplied = false, List<Label>? cells = null)
    {
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
            Margin = new Thickness(heading ? 9 : 8, 6),
            MouseFilter = MouseFilterMode.Ignore,
        };
        var nameCell = new BoxContainer
        {
            HorizontalExpand = true,
            SizeFlagsStretchRatio = 3,
            MinWidth = 112,
            SeparationOverride = 8,
            MouseFilter = MouseFilterMode.Ignore,
        };
        nameCell.AddChild(new PanelContainer
        {
            SetWidth = 6,
            PanelOverride = new StyleBoxFlat { BackgroundColor = reagentColor ?? Color.Transparent },
            MouseFilter = MouseFilterMode.Ignore,
        });
        var name = heading ? ThemeLabel(values[0]) : new Label { Text = values[0], FontColorOverride = Ink };
        name.HorizontalExpand = true;
        name.ClipText = true;
        name.ToolTip = values[0];
        name.MouseFilter = MouseFilterMode.Ignore;
        nameCell.AddChild(name);
        cells?.Add(name);
        row.AddChild(nameCell);
        for (var i = 1; i < values.Length; i++)
        {
            var cell = heading ? ThemeLabel(values[i], muted: true) : new Label
            {
                Text = values[i],
                FontColorOverride = supplied ? Accent : Muted,
            };
            cell.MinWidth = i == 1 ? 65 : 80;
            cell.HorizontalExpand = true;
            cell.ClipText = true;
            cell.ToolTip = values[i];
            cell.MouseFilter = MouseFilterMode.Ignore;
            row.AddChild(cell);
            cells?.Add(cell);
        }
        return row;
    }

    private void RebuildShop()
    {
        if (_state == null)
            return;

        _shop.RemoveAllChildren();
        foreach (var item in _state.Shop)
        {
            var locked = _state.ShopLevel < item.MinimumShopLevel;
            _cart.TryGetValue(item.ID, out var count);
            var name = item.Classified ? Loc.GetString("medical-orders-classified") : item.Entity;
            EntityPrototype? entity = null;
            if (!item.Classified && _prototypes.TryIndex<EntityPrototype>(item.Entity, out var indexed))
            {
                entity = indexed;
                name = entity.Name;
            }

            var panel = new PanelContainer
            {
                HorizontalExpand = true,
                Margin = new Thickness(0, 2),
                PanelOverride = SheetStyle(),
            };
            var row = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Horizontal,
                HorizontalExpand = true,
                Margin = new Thickness(8, 6),
                SeparationOverride = 10,
            };
            if (entity != null)
            {
                var icon = new EntityPrototypeView
                {
                    SetSize = new Vector2(40, 40),
                    Stretch = SpriteView.StretchMode.Fit,
                };
                icon.SetPrototype(entity.ID);
                row.AddChild(icon);
            }
            else
            {
                row.AddChild(new Label
                {
                    Text = "?",
                    MinSize = new Vector2(40, 40),
                    VerticalAlignment = VAlignment.Center,
                    FontColorOverride = Muted,
                });
            }

            var details = Column();
            var itemName = WrappedText(name);
            itemName.StyleClasses.Add("LabelHeading");
            details.AddChild(itemName);
            var price = new RichTextLabel { HorizontalExpand = true };
            price.SetMessage(item.Classified
                    ? Loc.GetString("medical-orders-shop-locked", ("level", item.MinimumShopLevel))
                    : Loc.GetString("medical-orders-shop-price", ("cost", item.Cost),
                        ("level", item.MinimumShopLevel)), locked ? Warning : Accent);
            details.AddChild(price);
            row.AddChild(details);

            var controls = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Horizontal,
                VerticalAlignment = VAlignment.Center,
                SeparationOverride = 5,
            };
            var remove = new Button { Text = "-", Disabled = count == 0 || _pendingPurchase != null };
            var add = new Button
            {
                Text = "+",
                Disabled = locked || count >= item.MaxCount || _pendingPurchase != null,
            };
            remove.OnPressed += _ => ChangeCount(item.ID, -1, item.MaxCount);
            add.OnPressed += _ => ChangeCount(item.ID, 1, item.MaxCount);
            controls.AddChild(remove);
            controls.AddChild(new Label
            {
                Text = count.ToString(),
                FontColorOverride = Ink,
                MinSize = new Vector2(25, 0),
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
            });
            controls.AddChild(add);
            row.AddChild(controls);
            panel.AddChild(row);
            _shop.AddChild(panel);
        }
        UpdateCart();
    }

    private void ChangeCount(string id, int delta, int max)
    {
        _cart.TryGetValue(id, out var current);
        var next = Math.Clamp(current + delta, 0, max);
        if (next == 0)
            _cart.Remove(id);
        else
            _cart[id] = next;
        RebuildShop();
    }

    private void UpdateCart(bool rebuildLines = true)
    {
        if (_state == null)
            return;
        long total = 0;
        if (rebuildLines)
            _cartLines.DisposeAllChildren();
        foreach (var item in _state.Shop)
        {
            if (_cart.TryGetValue(item.ID, out var count) && count > 0)
            {
                total += (long) item.Cost * count;
                var name = item.Entity;
                if (_prototypes.TryIndex<EntityPrototype>(item.Entity, out var entity))
                    name = entity.Name;
                if (rebuildLines)
                    _cartLines.AddChild(CartLine(item, name, count));
            }
        }
        if (rebuildLines && _cartLines.ChildCount == 0)
            _cartLines.AddChild(Info(Loc.GetString("medical-orders-cart-empty")));
        _cartSummary.Text = Loc.GetString("medical-orders-cart-total", ("total", total));
        _checkout.Visible = _state.Kind != MedicalOrderMachineKind.PatientReceiver;
        _checkout.Disabled = total == 0 || _pendingPurchase != null || total > _state.Points;
    }

    private void SubmitCart()
    {
        if (_state == null || _checkout.Disabled || _pendingPurchase != null)
            return;
        var id = Guid.NewGuid().ToString();
        _pendingPurchase = id;
        OnRequest?.Invoke(new MedicalOrderRequestMessage(MedicalOrderAction.Purchase,
            requestId: id,
            cart: _cart.Select(pair => new MedicalOrderShopCartLine(pair.Key, pair.Value)).ToArray()));
        RebuildShop();
    }

    public void ShowResult(MedicalOrderResultMessage result)
    {
        if (result.RequestId != _pendingPurchase)
            return;
        _pendingPurchase = null;
        if (result.Success)
            _cart.Clear();
        _notice.Text = Loc.GetString(result.Text);
        _notice.Visible = true;
        _notice.FontColorOverride = result.Success ? Color.LightGreen : Color.Orange;
        RebuildShop();
    }

    private void UpdateTimer()
    {
        if (_state == null)
            return;
        UpdateSpecialTimer();
        if (_state.Kind == MedicalOrderMachineKind.Reagent)
        {
            UpdateMarketNewsClock();
            _timer.Text = Loc.GetString("medical-orders-market-live-prices");
            return;
        }
        var target = _state.Active?.Deadline ?? _state.NextRefresh;
        var remaining = target - _timing.CurTime;
        if (remaining < TimeSpan.Zero)
            remaining = TimeSpan.Zero;
        _timer.Text = Loc.GetString(_state.Active == null ? "medical-orders-refresh-in" : "medical-orders-deadline-in",
            ("time", $"{(int) remaining.TotalMinutes:00}:{remaining.Seconds:00}"));
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        UpdateTimer();
    }
}
