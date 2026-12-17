// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared.DeadSpace._Soyuz.Credits;
using Robust.Shared.Configuration;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.Credits;

public enum PurchaseResult { Ok, UnknownProduct, InvalidProduct, AlreadyOwned, Insufficient, BlockedByPermanent, CategoryLimit, Unavailable, RequirementNotMet, SoldOut, Frozen }

public enum EquipResult { Ok, UnknownProduct, NotOwned, Permanent, BlockedByPermanent }

public enum AutoRenewResult { Ok, UnknownProduct, NotOwned, NotRenewable, Disabled }

/// <summary>
/// Всё, что нужно для бесплатной выдачи товара (промокод): срок, товары той же группы, лимит категории.
/// BlockedByPermanent = у игрока есть постоянный товар той же группы, новый надеть нельзя.
/// </summary>
public sealed record ProductGrantPlan(int? DurationDays, IReadOnlyCollection<string> Siblings,
    CategoryLimit? Limit, bool BlockedByPermanent);

public interface IShopService
{
    /// <summary>План выдачи товара игроку без оплаты. null = такого товара нет или он недоступен.</summary>
    Task<ProductGrantPlan?> GetGrantPlanAsync(Guid userId, string productId);

    Task<PurchaseResult> PurchaseAsync(Guid userId, string productId, bool auto = false);

    Task<AutoRenewResult> SetAutoRenewAsync(Guid userId, string productId, bool enabled);

    /// <summary>Надеть/снять купленный товар. Постоянные (permanent) товары снять нельзя.</summary>
    Task<EquipResult> SetEquippedAsync(Guid userId, string productId, bool equip);
}

public sealed partial class ShopService : IShopService
{
    [Dependency] private readonly ICreditRepository _repo = default!;
    [Dependency] private readonly ICreditPerkCache _perks = default!;
    [Dependency] private readonly ICreditWebhook _webhook = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly ICreditDiscordLinks _links = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> StockLocks = new();

    public async Task<PurchaseResult> PurchaseAsync(Guid userId, string productId, bool auto = false)
    {
        if (_cfg.GetCVar(SoyuzCreditsCCVars.Frozen))
            return PurchaseResult.Frozen;

        if (!_proto.TryIndex<CreditProductPrototype>(productId, out var product))
            return PurchaseResult.UnknownProduct;

        if (product.Price <= 0 || product.DurationDays is <= 0)
            return PurchaseResult.InvalidProduct;

        var now = DateTime.UtcNow;

        if (!CreditShopRules.IsAvailable(product, now))
            return PurchaseResult.Unavailable;

        var hours = (int) (await _repo.GetPlaytimeSecondsAsync(userId) / 3600);
        var hasDiscord = product.RequiresDiscord && await _links.GetDiscordIdAsync(userId) != null;
        if (CreditShopRules.LockReason(product, hours, hasDiscord) != null)
            return PurchaseResult.RequirementNotMet;

        var owned = await _repo.GetOwnedAsync(userId);
        if (!owned.ContainsKey(product.ID) && HasPermanentSibling(owned, product))
            return PurchaseResult.BlockedByPermanent;

        SemaphoreSlim? gate = null;
        if (product.Stock != null)
        {
            gate = StockLocks.GetOrAdd(product.ID, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync();
        }

        try
        {
            if (product.Stock is { } stock && await _repo.GetSoldCountAsync(product.ID) >= stock)
                return PurchaseResult.SoldOut;

            var siblings = SiblingPrototypes(product).Select(p => p.ID).ToList();
            var price = CreditShopRules.EffectivePrice(product, now); // цена со скидкой фиксируется в записи покупки
            var result = await _repo.TryPurchaseAsync(userId, product.ID, price, product.DurationDays, siblings,
                GetCategoryLimit(product), auto);

            switch (result)
            {
                case PurchaseDbResult.Ok:
                    await _perks.RefreshAsync(userId);

                    if (!auto && product.ProductType == CreditProductType.DiscordTitle)
                    {
                        DateTime? expires = _perks.TryGetOwned(userId, product.ID, out var info) ? info.ExpiresAt : null;
                        await _webhook.NotifyRolePurchaseAsync(userId, Loc.GetString(product.Name), expires);
                    }

                    return PurchaseResult.Ok;
                case PurchaseDbResult.AlreadyOwned:
                    return PurchaseResult.AlreadyOwned;
                case PurchaseDbResult.CategoryLimit:
                    return PurchaseResult.CategoryLimit;
                default:
                    return PurchaseResult.Insufficient;
            }
        }
        finally
        {
            gate?.Release();
        }
    }

    public async Task<EquipResult> SetEquippedAsync(Guid userId, string productId, bool equip)
    {
        if (!_proto.TryIndex<CreditProductPrototype>(productId, out var product))
            return EquipResult.UnknownProduct;

        if (!equip && product.Permanent)
            return EquipResult.Permanent;

        if (equip)
        {
            var owned = await _repo.GetOwnedAsync(userId);
            if (HasPermanentSibling(owned, product))
                return EquipResult.BlockedByPermanent;
        }

        var siblings = equip
            ? SiblingPrototypes(product).Select(p => p.ID).ToList()
            : new List<string>();

        var result = await _repo.SetEquippedAsync(userId, product.ID, equip, siblings);
        if (result == EquipDbResult.NotOwned)
            return EquipResult.NotOwned;

        await _perks.RefreshAsync(userId);
        return EquipResult.Ok;
    }

    public async Task<AutoRenewResult> SetAutoRenewAsync(Guid userId, string productId, bool enabled)
    {
        if (!_proto.TryIndex<CreditProductPrototype>(productId, out var product))
            return AutoRenewResult.UnknownProduct;

        if (enabled && !_cfg.GetCVar(SoyuzCreditsCCVars.AutoRenewEnabled))
            return AutoRenewResult.Disabled;

        if (product.DurationDays is not > 0)
            return AutoRenewResult.NotRenewable;

        var owned = await _repo.GetOwnedAsync(userId);
        if (!owned.TryGetValue(product.ID, out var info))
            return AutoRenewResult.NotOwned;

        if (info.ExpiresAt == null)
            return AutoRenewResult.NotRenewable;

        var result = await _repo.SetAutoRenewAsync(userId, product.ID, enabled);
        if (result == EquipDbResult.NotOwned)
            return AutoRenewResult.NotOwned;

        await _perks.RefreshAsync(userId);
        return AutoRenewResult.Ok;
    }

    public async Task<ProductGrantPlan?> GetGrantPlanAsync(Guid userId, string productId)
    {
        if (!_proto.TryIndex<CreditProductPrototype>(productId, out var product))
            return null;

        if (product.DurationDays is <= 0)
            return null;

        var owned = await _repo.GetOwnedAsync(userId);
        var blocked = !owned.ContainsKey(product.ID) && HasPermanentSibling(owned, product);
        var siblings = SiblingPrototypes(product).Select(p => p.ID).ToList();

        return new ProductGrantPlan(product.DurationDays, siblings, GetCategoryLimit(product), blocked);
    }

    /// <summary>
    /// Лимит категории товара: сколько товаров из неё можно иметь одновременно.
    /// null = у товара нет категории или у категории нет лимита.
    /// </summary>
    private CategoryLimit? GetCategoryLimit(CreditProductPrototype product)
    {
        if (product.Category is not { } categoryId || !_proto.TryIndex(categoryId, out var category))
            return null;

        if (category.MaxOwned is not { } max || max <= 0)
            return null;

        var ids = _proto.EnumeratePrototypes<CreditProductPrototype>()
            .Where(p => p.Category is { } c && c.Id == categoryId.Id)
            .Select(p => p.ID)
            .ToList();

        return new CategoryLimit(ids, max);
    }

    /// <summary>У игрока есть действующий постоянный товар из той же группы (он блокирует остальные).</summary>
    private bool HasPermanentSibling(Dictionary<string, OwnedProduct> owned, CreditProductPrototype product)
    {
        return SiblingPrototypes(product).Any(s => s.Permanent && owned.ContainsKey(s.ID));
    }

    /// <summary>
    /// Товары, которые нельзя носить одновременно с данным: та же exclusiveGroup,
    /// а также любые два цвета OOC (цвет ника всегда один).
    /// </summary>
    private IEnumerable<CreditProductPrototype> SiblingPrototypes(CreditProductPrototype product)
    {
        foreach (var other in _proto.EnumeratePrototypes<CreditProductPrototype>())
        {
            if (other.ID == product.ID)
                continue;

            var sameGroup = !string.IsNullOrEmpty(product.ExclusiveGroup) && other.ExclusiveGroup == product.ExclusiveGroup;
            var bothOocColor = product.ProductType == CreditProductType.OocColor
                               && other.ProductType == CreditProductType.OocColor;

            if (sameGroup || bothOocColor)
                yield return other;
        }
    }
}