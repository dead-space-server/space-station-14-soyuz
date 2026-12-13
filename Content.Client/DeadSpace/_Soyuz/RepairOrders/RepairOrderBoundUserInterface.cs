// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
// © 2026 Ezio50 — Ezio Custom License v1.0 (только для материалов Ezio50) — https://github.com/Ezio50/Ezio-License/blob/9d6b64fe8412541e5a0fc15939189433bf897108/LICENSE

using Content.Shared.DeadSpace._Soyuz.RepairOrders;

namespace Content.Client.DeadSpace._Soyuz.RepairOrders;

public sealed class RepairOrderBoundUserInterface : BoundUserInterface
{
    private RepairOrderWindow? _window;

    public RepairOrderBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        var shop = EntMan.System<RepairOrderShopSystem>();
        var draft = PlayerManager.LocalEntity is { } actor
            ? shop.GetDraft(Owner, actor)
            : new RepairOrderShopDraft();
        _window = new RepairOrderWindow(draft);
        _window.OnAccept += runtimeId => SendMessage(new RepairOrderAcceptMessage(runtimeId));
        _window.OnComplete += (runtimeId, allowIncomplete) => SendMessage(new RepairOrderCompleteMessage(runtimeId, allowIncomplete));
        _window.OnRetain += (runtimeId, allowIncomplete, price) => SendMessage(new RepairOrderCompleteMessage(runtimeId, allowIncomplete, retain: true, expectedRetentionCost: price));
        _window.OnPrintReport += runtimeId => SendMessage(new RepairOrderPrintReportMessage(runtimeId));
        _window.OnShopPurchase += SendMessage;
        _window.OnShopStatusRequest += requestId => shop.RequestStatus(Owner, requestId);
        _window.OnClose += Close;
        _window.OpenCentered();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is RepairOrderBoundUserInterfaceState repairState)
            _window?.UpdateState(repairState);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (!disposing)
            return;

        _window?.SaveDraft();
        _window?.Close();
        _window?.Dispose();
    }
}
