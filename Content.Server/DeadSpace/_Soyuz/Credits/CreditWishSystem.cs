// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Threading.Tasks;
using Content.Shared.DeadSpace._Soyuz.Credits;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.Credits;

public sealed class CreditWishSystem : EntitySystem
{
    [Dependency] private readonly ICreditRepository _repo = default!;
    [Dependency] private readonly CreditCommunityStore _store = default!;
    [Dependency] private readonly CreditEventSystem _events = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly ICreditNotifier _notifier = default!;

    private const float IntervalSeconds = 600f;
    private float _accum = IntervalSeconds - 200f;
    private bool _running;

    public override void Update(float frameTime)
    {
        _accum += frameTime;
        if (_accum < IntervalSeconds || _running)
            return;

        _accum = 0f;
        _running = true;
        Run();
    }

    private async void Run()
    {
        try
        {
            await CheckAsync();
        }
        catch (Exception e)
        {
            Log.Error($"Ошибка проверки списков желаемого: {e}");
        }
        finally
        {
            _running = false;
        }
    }

    private async Task CheckAsync()
    {
        var all = await _store.GetAllWishesAsync();
        var now = DateTime.UtcNow;

        foreach (var (user, wishes) in all)
        {
            var balance = await _repo.GetBalanceAsync(user);
            var owned = await _repo.GetOwnedAsync(user);

            foreach (var wish in wishes)
            {
                if (owned.ContainsKey(wish.ProductId)
                    || !_proto.TryIndex<CreditProductPrototype>(wish.ProductId, out var product))
                {
                    await _store.RemoveWishAsync(user, wish.ProductId);
                    continue;
                }

                var name = Loc.GetString(product.Name);
                var available = CreditShopRules.IsAvailable(product, now);
                var price = CreditShopRules.EffectivePrice(product, now);
                var affordable = available && balance >= price;

                if (!wish.Available && available)
                    _events.Publish(CreditEventKind.WishAvailable, user, product.ID, name, price);
                else if (available && wish.LastPrice > 0 && price < wish.LastPrice)
                    _events.Publish(CreditEventKind.WishDiscount, user, product.ID, name, price, hours: wish.LastPrice);

                if (!wish.Affordable && affordable)
                {
                    _notifier.Notify(user, Loc.GetString("credits-notify-wish-affordable", ("product", name), ("price", price)));
                    _events.Publish(CreditEventKind.WishAffordable, user, product.ID, name, price);
                }

                if (available != wish.Available || price != wish.LastPrice || affordable != wish.Affordable)
                    await _store.UpdateWishStateAsync(user, product.ID, price, available, affordable);
            }
        }
    }
}
