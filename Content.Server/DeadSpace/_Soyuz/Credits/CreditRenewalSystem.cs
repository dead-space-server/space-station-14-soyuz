// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Content.Shared.DeadSpace._Soyuz.Credits;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.Credits;

public sealed class CreditRenewalSystem : EntitySystem
{
    [Dependency] private readonly ICreditRepository _repo = default!;
    [Dependency] private readonly IShopService _shop = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly ICreditNotifier _notifier = default!;
    [Dependency] private readonly ICreditWebhook _webhook = default!;
    [Dependency] private readonly CreditEventSystem _events = default!;

    private const float IntervalSeconds = 300f;

    private float _accum = IntervalSeconds - 90f;
    private bool _running;

    private readonly HashSet<(Guid User, string Product, DateTime Expires)> _failedNotified = new();

    public override void Update(float frameTime)
    {
        _accum += frameTime;
        if (_accum < IntervalSeconds)
            return;

        _accum = 0f;

        if (_running
            || !_cfg.GetCVar(SoyuzCreditsCCVars.AutoRenewEnabled)
            || _cfg.GetCVar(SoyuzCreditsCCVars.Frozen))
        {
            return;
        }

        _running = true;
        Run();
    }

    private async void Run()
    {
        try
        {
            await RenewAsync();
        }
        catch (Exception e)
        {
            Log.Error($"Ошибка автопродления Советских кредитов: {e}");
        }
        finally
        {
            _running = false;
        }
    }

    private async Task RenewAsync()
    {
        var ahead = Math.Max(1, _cfg.GetCVar(SoyuzCreditsCCVars.AutoRenewAheadHours));
        var due = await _repo.GetAutoRenewDueAsync(DateTime.UtcNow.AddHours(ahead));

        foreach (var item in due)
        {
            if (_cfg.GetCVar(SoyuzCreditsCCVars.Frozen))
                return;

            if (!_proto.TryIndex<CreditProductPrototype>(item.ProductId, out var product) || product.DurationDays is not > 0)
                continue;

            var name = Loc.GetString(product.Name);
            var result = await _shop.PurchaseAsync(item.UserId, item.ProductId, auto: true);

            switch (result)
            {
                case PurchaseResult.Ok:
                    await OnRenewedAsync(item, product, name);
                    break;
                case PurchaseResult.Frozen:
                    return;
                default:
                    OnFailed(item, name, result);
                    break;
            }
        }

        var cutoff = DateTime.UtcNow.AddDays(-1);
        _failedNotified.RemoveWhere(k => k.Expires < cutoff);
    }

    private async Task OnRenewedAsync(ActiveOwned item, CreditProductPrototype product, string name)
    {
        var price = CreditShopRules.EffectivePrice(product, DateTime.UtcNow);

        DateTime? newExpiry = null;
        var owned = await _repo.GetOwnedAsync(item.UserId);
        if (owned.TryGetValue(item.ProductId, out var info))
            newExpiry = info.ExpiresAt;

        var until = newExpiry is { } e ? e.ToString("yyyy-MM-dd HH:mm") + " UTC" : "—";
        _notifier.Notify(item.UserId, Loc.GetString("credits-notify-autorenew-ok",
            ("product", name), ("price", price), ("date", until)));

        _events.Publish(CreditEventKind.Renewed, item.UserId, item.ProductId, name, price, newExpiry);

        await _webhook.LogGrantAsync(item.UserId, null, null, -price, CreditTransactionType.Purchase,
            $"Автопродление: {item.ProductId}");
    }

    private void OnFailed(ActiveOwned item, string name, PurchaseResult result)
    {
        if (item.ExpiresAt is not { } expires || !_failedNotified.Add((item.UserId, item.ProductId, expires)))
            return;

        var key = $"credits-notify-autorenew-failed-{result.ToString().ToLowerInvariant()}";
        var text = Loc.TryGetString(key, out var localized)
            ? localized
            : Loc.GetString("credits-notify-autorenew-failed-other");

        _notifier.Notify(item.UserId, Loc.GetString("credits-notify-autorenew-failed",
            ("product", name), ("reason", text)));

        _events.Publish(CreditEventKind.RenewFailed, item.UserId, item.ProductId, name,
            expiresAt: expires, reason: result.ToString());
    }
}
