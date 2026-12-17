// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Web;
using Content.Server.Administration;
using Content.Shared.DeadSpace._Soyuz.Credits;
using Robust.Server.ServerStatus;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.Credits;

/// <summary>
/// HTTP API для Discord-бота (на порту статуса сервера, пути /soyuz/credits/...)
/// </summary>
public sealed partial class CreditApiSystem : EntitySystem
{
    [Dependency] private readonly IStatusHost _status = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly ITaskManager _tasks = default!;
    [Dependency] private readonly IPlayerLocator _locator = default!;
    [Dependency] private readonly ICreditRepository _repo = default!;
    [Dependency] private readonly ICreditDiscordLinks _links = default!;
    [Dependency] private readonly IPromoService _promos = default!;
    [Dependency] private readonly ICreditRateLimiter _limiter = default!;
    [Dependency] private readonly ICreditService _credits = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IShopService _shop = default!;
    [Dependency] private readonly CreditEventSystem _events = default!;
    [Dependency] private readonly CreditCommunityStore _store = default!;

    private readonly Dictionary<string, (DateTime At, object Data)> _publicCache = new();

    private const string Prefix = "/soyuz/credits/";
    private const int TopMax = 25;
    private static readonly TimeSpan TopCacheTime = TimeSpan.FromMinutes(1);

    private readonly Queue<(DateTime At, long Amount)> _apiGrants = new();
    private DateTime _topAt = DateTime.MinValue;
    private List<TopRow> _top = new();

    private DateTime _publicShopAt = DateTime.MinValue;
    private object? _publicShop;
    private DateTime _publicTopAt = DateTime.MinValue;
    private object? _publicTop;

    public override void Initialize()
    {
        base.Initialize();
        _status.AddHandler(HandleAsync);
    }

    private async Task<bool> HandleAsync(IStatusHandlerContext context)
    {
        var path = context.Url.AbsolutePath;
        if (!path.StartsWith(Prefix, StringComparison.Ordinal))
            return false;

        var route = path[Prefix.Length..].Trim('/');
        var method = context.RequestMethod;

        if (route.StartsWith("public/", StringComparison.Ordinal))
            return await HandlePublicAsync(context, method, route);

        var token = _cfg.GetCVar(SoyuzCreditsCCVars.ApiToken);
        if (string.IsNullOrEmpty(token))
            return false;

        if (!IsAuthorized(context, token))
        {
            await context.RespondJsonAsync(new { error = "unauthorized" }, HttpStatusCode.Unauthorized);
            return true;
        }

        if (_cfg.GetCVar(SoyuzCreditsCCVars.Frozen))
        {
            await context.RespondJsonAsync(new { error = "frozen" }, HttpStatusCode.ServiceUnavailable);
            return true;
        }

        try
        {
            await OnMainThread(() => RouteAsync(context, method, route));
        }
        catch (Exception e)
        {
            Log.Error($"API Кредитов: {e}");
            await context.RespondJsonAsync(new { error = "internal_error" }, HttpStatusCode.InternalServerError);
        }

        return true;
    }

    private async Task RouteAsync(IStatusHandlerContext context, HttpMethod method, string route)
    {
        if (method == HttpMethod.Get && route == "balance")
            await BalanceAsync(context);
        else if (method == HttpMethod.Get && route == "top")
            await TopAsync(context);
        else if (method == HttpMethod.Post && route == "link")
            await LinkAsync(context);
        else if (method == HttpMethod.Post && route == "promo/redeem")
            await RedeemAsync(context);
        else if (method == HttpMethod.Post && route == "promo/create")
            await CreatePromoAsync(context);
        else if (method == HttpMethod.Get && route == "history")
            await HistoryAsync(context);
        else if (method == HttpMethod.Get && route == "shop")
            await ShopAsync(context);
        else if (method == HttpMethod.Get && route == "roles")
            await RolesAsync(context);
        else if (method == HttpMethod.Get && route == "expiring")
            await ExpiringAsync(context);
        else if (method == HttpMethod.Get && route == "stats")
            await StatsAsync(context);
        else if (method == HttpMethod.Post && route == "give")
            await GiveAsync(context);
        else if (method == HttpMethod.Post && route == "take")
            await TakeAsync(context);
        else if (method == HttpMethod.Post && route == "refund")
            await RefundAsync(context);
        else if (method == HttpMethod.Get && route == "profile")
            await ProfileAsync(context);
        else if (method == HttpMethod.Get && route == "inventory")
            await InventoryAsync(context);
        else if (method == HttpMethod.Post && route == "autorenew")
            await AutoRenewAsync(context);
        else if (method == HttpMethod.Get && route == "events")
            await EventsAsync(context);
        else if (method == HttpMethod.Get && route == "promo/list")
            await PromoListAsync(context);
        else if (method == HttpMethod.Get && route == "promo/info")
            await PromoInfoAsync(context);
        else if (method == HttpMethod.Post && route == "promo/disable")
            await PromoDisableAsync(context);
        else if (method == HttpMethod.Get && route == "stats/daily")
            await StatsDailyAsync(context);
        else if (method == HttpMethod.Get && route == "stats/online")
            await JsonQueryAsync(context, "days", 7, 1, 60, days => BuildOnlineAsync(days));
        else if (method == HttpMethod.Get && route == "honor")
            await context.RespondJsonAsync(await BuildHonorAsync());
        else if (method == HttpMethod.Get && route == "achievements")
            await AchievementsAsync(context);
        else if (method == HttpMethod.Get && route == "wishlist")
            await WishlistAsync(context);
        else if (method == HttpMethod.Post && route == "wishlist")
            await WishlistChangeAsync(context);
        else if (method == HttpMethod.Get && route == "dossier")
            await DossierAsync(context);
        else if (method == HttpMethod.Post && route == "feedback")
            await FeedbackAsync(context);
        else if (method == HttpMethod.Get && route == "feedback/summary")
            await JsonQueryAsync(context, "days", 14, 1, 90, days => BuildFeedbackSummaryAsync(days));
        else if (method == HttpMethod.Post && route == "chronicle/add")
            await ChronicleAddAsync(context);
        else
            await context.RespondJsonAsync(new { error = "not_found" }, HttpStatusCode.NotFound);
    }

    private async Task BalanceAsync(IStatusHandlerContext context)
    {
        var discordId = HttpUtility.ParseQueryString(context.Url.Query)["discordId"] ?? "";
        if (!ValidDiscordId(discordId))
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (await _links.FindUserAsync(discordId) is not { } user)
        {
            await context.RespondJsonAsync(new { error = "not_linked" }, HttpStatusCode.NotFound);
            return;
        }

        if (!_limiter.TryAcquire(user, CreditRateKind.Browse))
        {
            await context.RespondJsonAsync(new { error = "rate_limited" }, (HttpStatusCode) 429);
            return;
        }

        var balance = await _repo.GetBalanceAsync(user);
        var seconds = await _repo.GetPlaytimeSecondsAsync(user);
        await context.RespondJsonAsync(new
        {
            username = await NameOfAsync(user),
            balance,
            playtimeHours = seconds / 3600,
        });
    }

    private async Task TopAsync(IStatusHandlerContext context)
    {
        var count = int.TryParse(HttpUtility.ParseQueryString(context.Url.Query)["count"], out var c)
            ? Math.Clamp(c, 1, TopMax)
            : 10;

        if (DateTime.UtcNow - _topAt > TopCacheTime)
        {
            var rows = await _repo.GetTopBalancesAsync(TopMax);
            var list = new List<TopRow>();
            foreach (var row in rows)
                list.Add(new TopRow(await NameOfAsync(row.UserId), row.Balance));

            _top = list;
            _topAt = DateTime.UtcNow;
        }

        await context.RespondJsonAsync(new
        {
            top = _top.Take(count).Select(r => new { username = r.Username, balance = r.Balance }).ToList(),
        });
    }

    private async Task LinkAsync(IStatusHandlerContext context)
    {
        var req = await context.RequestBodyJsonAsync<LinkRequest>();
        if (req == null || !ValidDiscordId(req.DiscordId) || string.IsNullOrWhiteSpace(req.Code))
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        var (result, userId) = await _links.LinkAsync(req.DiscordId, req.Code);
        switch (result)
        {
            case DiscordLinkResult.Ok:
                await context.RespondJsonAsync(new { username = await NameOfAsync(userId!.Value) });
                break;
            case DiscordLinkResult.InvalidCode:
                await context.RespondJsonAsync(new { error = "invalid_code" }, HttpStatusCode.NotFound);
                break;
            case DiscordLinkResult.DiscordAlreadyLinked:
                await context.RespondJsonAsync(new { error = "discord_already_linked" }, HttpStatusCode.Conflict);
                break;
            default:
                await context.RespondJsonAsync(new { error = "user_already_linked" }, HttpStatusCode.Conflict);
                break;
        }
    }

    private async Task RedeemAsync(IStatusHandlerContext context)
    {
        var req = await context.RequestBodyJsonAsync<RedeemRequest>();
        if (req == null || !ValidDiscordId(req.DiscordId) || string.IsNullOrWhiteSpace(req.Code))
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (await _links.FindUserAsync(req.DiscordId) is not { } user)
        {
            await context.RespondJsonAsync(new { error = "not_linked" }, HttpStatusCode.NotFound);
            return;
        }

        if (!_limiter.TryAcquire(user, CreditRateKind.Code))
        {
            await context.RespondJsonAsync(new { error = "rate_limited" }, (HttpStatusCode) 429);
            return;
        }

        var outcome = await _promos.RedeemAsync(user, req.Code);
        await context.RespondJsonAsync(new
        {
            result = outcome.Result.ToString(),
            credits = outcome.Credits,
            productId = outcome.ProductId,
        });
    }

    private async Task CreatePromoAsync(IStatusHandlerContext context)
    {
        var req = await context.RequestBodyJsonAsync<CreatePromoRequest>();
        if (req == null)
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (req.MaxUses is not > 0)
        {
            await context.RespondJsonAsync(new { error = "max_uses_required" }, HttpStatusCode.BadRequest);
            return;
        }

        if (req.Credits > 0 && !TryReserveApiGrant(req.Credits * req.MaxUses.Value))
        {
            await context.RespondJsonAsync(new { error = "api_limit" }, (HttpStatusCode) 429);
            return;
        }

        var explicitCode = string.IsNullOrWhiteSpace(req.Code) ? null : req.Code.Trim();
        string code;
        PromoResult result;

        if (explicitCode != null)
        {
            code = explicitCode;
            result = await _promos.CreateAsync(code, req.Credits, req.ProductId, req.MaxUses, req.ExpiresInDays, null);
        }
        else
        {
            code = CreditPromoService.GenerateCode();
            result = PromoResult.AlreadyExists;
            for (var attempt = 0; attempt < 5 && result == PromoResult.AlreadyExists; attempt++)
            {
                code = CreditPromoService.GenerateCode();
                result = await _promos.CreateAsync(code, req.Credits, req.ProductId, req.MaxUses, req.ExpiresInDays, null);
            }
        }

        if (result != PromoResult.Ok)
        {
            var status = result == PromoResult.AlreadyExists ? HttpStatusCode.Conflict : HttpStatusCode.BadRequest;
            await context.RespondJsonAsync(new { error = result.ToString() }, status);
            return;
        }

        Log.Info($"API: промокод {code.ToUpperInvariant()} создан ({req.CreatedBy ?? "не указано"})");
        await context.RespondJsonAsync(new { code = code.ToUpperInvariant() });
    }

    private async Task HistoryAsync(IStatusHandlerContext context)
    {
        var query = HttpUtility.ParseQueryString(context.Url.Query);
        var discordId = query["discordId"] ?? "";
        var page = int.TryParse(query["page"], out var p) ? Math.Max(0, p) : 0;

        if (!ValidDiscordId(discordId))
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (await _links.FindUserAsync(discordId) is not { } user)
        {
            await context.RespondJsonAsync(new { error = "not_linked" }, HttpStatusCode.NotFound);
            return;
        }

        if (!_limiter.TryAcquire(user, CreditRateKind.Browse))
        {
            await context.RespondJsonAsync(new { error = "rate_limited" }, (HttpStatusCode) 429);
            return;
        }

        var (entries, hasMore) = await _repo.GetLogAsync(user, page, 10);
        await context.RespondJsonAsync(new
        {
            page,
            hasMore,
            entries = entries.Select(e => new
            {
                amount = e.Amount,
                type = e.Type.ToString(),
                reason = e.Reason,
                createdAt = e.CreatedAtUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
            }).ToList(),
        });
    }

    private async Task ShopAsync(IStatusHandlerContext context)
    {
        var text = (HttpUtility.ParseQueryString(context.Url.Query)["query"] ?? "").Trim();
        var now = DateTime.UtcNow;
        var sold = await _repo.GetSoldCountsAsync();

        var items = new List<object>();
        foreach (var product in _proto.EnumeratePrototypes<CreditProductPrototype>().OrderBy(p => p.Price))
        {
            if (!CreditShopRules.IsAvailable(product, now))
                continue;

            var name = Loc.GetString(product.Name);
            if (text.Length > 0 && !name.Contains(text, StringComparison.CurrentCultureIgnoreCase))
                continue;

            var category = product.Category is { } c && _proto.TryIndex(c, out var cat) ? Loc.GetString(cat.Name) : null;
            items.Add(new
            {
                id = product.ID,
                name,
                category,
                price = CreditShopRules.EffectivePrice(product, now),
                originalPrice = product.Price,
                discountPercent = CreditShopRules.ActiveDiscount(product, now),
                durationDays = product.DurationDays,
                stockLeft = product.Stock is { } stock ? Math.Max(0, stock - sold.GetValueOrDefault(product.ID)) : -1,
            });

            if (items.Count >= 25)
                break;
        }

        await context.RespondJsonAsync(new { products = items });
    }

    private async Task RolesAsync(IStatusHandlerContext context)
    {
        var productIds = _proto.EnumeratePrototypes<CreditProductPrototype>()
            .Where(p => p.ProductType == CreditProductType.DiscordTitle)
            .Select(p => p.ID)
            .ToList();

        var owned = await _repo.GetActiveOwnedAsync(productIds, null);
        var discord = await _repo.GetDiscordIdsAsync(owned.Select(o => o.UserId).Distinct().ToList());

        await context.RespondJsonAsync(new
        {
            productIds,
            holders = owned
                .Where(o => discord.ContainsKey(o.UserId))
                .Select(o => new { discordId = discord[o.UserId], productId = o.ProductId, expiresAt = o.ExpiresAt?.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'") })
                .ToList(),
        });
    }

    private async Task ExpiringAsync(IStatusHandlerContext context)
    {
        var days = int.TryParse(HttpUtility.ParseQueryString(context.Url.Query)["days"], out var d) ? Math.Clamp(d, 1, 14) : 3;

        var owned = await _repo.GetActiveOwnedAsync(null, DateTime.UtcNow.AddDays(days));
        var discord = await _repo.GetDiscordIdsAsync(owned.Select(o => o.UserId).Distinct().ToList());

        await context.RespondJsonAsync(new
        {
            items = owned
                .Where(o => discord.ContainsKey(o.UserId))
                .Select(o => new
                {
                    discordId = discord[o.UserId],
                    productId = o.ProductId,
                    name = _proto.TryIndex<CreditProductPrototype>(o.ProductId, out var product) ? Loc.GetString(product.Name) : o.ProductId,
                    expiresAt = o.ExpiresAt?.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
                })
                .ToList(),
        });
    }

    private async Task StatsAsync(IStatusHandlerContext context)
    {
        var days = int.TryParse(HttpUtility.ParseQueryString(context.Url.Query)["days"], out var d) ? Math.Clamp(d, 1, 90) : 7;
        var s = await _repo.GetEconomyStatsAsync(DateTime.UtcNow.AddDays(-days));

        await context.RespondJsonAsync(new
        {
            days,
            inCirculation = s.InCirculation,
            playersWithBalance = s.PlayersWithBalance,
            issued = s.Issued,
            spent = s.Spent,
            taken = s.Taken,
            refunded = s.Refunded,
            topProducts = s.TopProducts.Select(t => new
            {
                name = _proto.TryIndex<CreditProductPrototype>(t.ProductId, out var product) ? Loc.GetString(product.Name) : t.ProductId,
                count = t.Count,
                revenue = t.Revenue,
            }).ToList(),
        });
    }

    private async Task GiveAsync(IStatusHandlerContext context)
    {
        var req = await context.RequestBodyJsonAsync<AmountRequest>();
        if (req == null || !ValidDiscordId(req.DiscordId) || string.IsNullOrWhiteSpace(req.Reason))
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (await _links.FindUserAsync(req.DiscordId) is not { } user)
        {
            await context.RespondJsonAsync(new { error = "not_linked" }, HttpStatusCode.NotFound);
            return;
        }

        if (req.Amount <= 0 || !TryReserveApiGrant(req.Amount))
        {
            await context.RespondJsonAsync(new { error = req.Amount <= 0 ? "bad_request" : "api_limit" },
                req.Amount <= 0 ? HttpStatusCode.BadRequest : (HttpStatusCode) 429);
            return;
        }

        var result = await _credits.GiveAsync(user, req.Amount, WithActor(req), null);
        if (result != CreditResult.Ok)
            _apiGrants.Enqueue((DateTime.UtcNow, -req.Amount));

        await RespondResultAsync(context, result);
    }

    private async Task TakeAsync(IStatusHandlerContext context)
    {
        var req = await context.RequestBodyJsonAsync<AmountRequest>();
        if (req == null || !ValidDiscordId(req.DiscordId) || string.IsNullOrWhiteSpace(req.Reason))
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (await _links.FindUserAsync(req.DiscordId) is not { } user)
        {
            await context.RespondJsonAsync(new { error = "not_linked" }, HttpStatusCode.NotFound);
            return;
        }

        await RespondResultAsync(context, await _credits.TakeAsync(user, req.Amount, WithActor(req), null));
    }

    private async Task RefundAsync(IStatusHandlerContext context)
    {
        var req = await context.RequestBodyJsonAsync<AmountRequest>();
        if (req == null || !ValidDiscordId(req.DiscordId) || string.IsNullOrWhiteSpace(req.Reason)
            || string.IsNullOrWhiteSpace(req.ProductId))
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (await _links.FindUserAsync(req.DiscordId) is not { } user)
        {
            await context.RespondJsonAsync(new { error = "not_linked" }, HttpStatusCode.NotFound);
            return;
        }

        var refund = await _credits.RefundAsync(user, req.ProductId, WithActor(req), null);
        if (refund.Result == CreditResult.Ok)
            await context.RespondJsonAsync(new { result = "Ok", amount = refund.Amount });
        else
            await RespondResultAsync(context, refund.Result);
    }

    private static async Task RespondResultAsync(IStatusHandlerContext context, CreditResult result)
    {
        if (result == CreditResult.Ok)
            await context.RespondJsonAsync(new { result = "Ok" });
        else
            await context.RespondJsonAsync(new { result = result.ToString() }, HttpStatusCode.BadRequest);
    }

    private static string WithActor(AmountRequest req)
    {
        var reason = req.Reason.Trim();
        if (reason.Length > 150)
            reason = reason[..150];

        return $"{reason} (Discord: {Trim(req.Actor, 60)})";
    }

    private static string Trim(string? s, int max) => string.IsNullOrEmpty(s) ? "?" : s.Length <= max ? s : s[..max];

    /// <summary>Резервирует сумму в суточном лимите выдачи через API. false = лимит исчерпан или выдача выключена</summary>
    private bool TryReserveApiGrant(long amount)
    {
        var limit = _cfg.GetCVar(SoyuzCreditsCCVars.ApiGrantDailyLimit);
        if (limit <= 0)
            return false;

        var cutoff = DateTime.UtcNow.AddHours(-24);
        while (_apiGrants.Count > 0 && _apiGrants.Peek().At < cutoff)
            _apiGrants.Dequeue();

        if (_apiGrants.Sum(g => g.Amount) + amount > limit)
            return false;

        _apiGrants.Enqueue((DateTime.UtcNow, amount));
        return true;
    }

    private const string IsoFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    private async Task ProfileAsync(IStatusHandlerContext context)
    {
        var discordId = HttpUtility.ParseQueryString(context.Url.Query)["discordId"] ?? "";
        if (!ValidDiscordId(discordId))
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (await _links.FindUserAsync(discordId) is not { } user)
        {
            await context.RespondJsonAsync(new { error = "not_linked" }, HttpStatusCode.NotFound);
            return;
        }

        if (!_limiter.TryAcquire(user, CreditRateKind.Browse))
        {
            await context.RespondJsonAsync(new { error = "rate_limited" }, (HttpStatusCode) 429);
            return;
        }

        var week = CreditWeeks.WeekOf(DateTime.UtcNow);
        var weekSeconds = await _repo.GetWeeklySecondsAsync(user, week);

        int? place = null;
        if (weekSeconds > 0)
        {
            var top = await _repo.GetWeeklyTopAsync(week, 100, 1);
            for (var i = 0; i < top.Count; i++)
            {
                if (top[i].UserId == user)
                {
                    place = i + 1;
                    break;
                }
            }
        }

        var owned = await _repo.GetOwnedAsync(user);
        var seconds = await _repo.GetPlaytimeSecondsAsync(user);

        var day = CreditWeeks.DayOf(DateTime.UtcNow, _cfg.GetCVar(SoyuzCreditsCCVars.StreakUtcOffsetHours));
        var streak = await _store.GetStreakAsync(user, day);
        var unlocked = await _store.GetAchievementsAsync(user);
        var badges = unlocked
            .Select(u => _proto.TryIndex<CreditAchievementPrototype>(u.Id, out var a) ? a : null)
            .Where(a => a != null)
            .OrderBy(a => a!.Priority)
            .Take(8)
            .Select(a => new { icon = a!.Icon, name = AchievementName(a) })
            .ToList();
        var goal = await BuildWishlistAsync(user, 1);

        await context.RespondJsonAsync(new
        {
            streak = new
            {
                current = streak.Current,
                best = streak.Best,
                countedToday = streak.CountedToday,
                atRisk = streak.AtRisk,
                todayMinutes = streak.TodaySeconds / 60,
                needMinutes = Math.Max(1, _cfg.GetCVar(SoyuzCreditsCCVars.StreakMinMinutes)),
            },
            achievementCount = unlocked.Count,
            badges,
            goal = goal.Items.FirstOrDefault(),
            username = await NameOfAsync(user),
            balance = await _repo.GetBalanceAsync(user),
            playtimeHours = seconds / 3600,
            weekHours = weekSeconds / 3600.0,
            weekPlace = place,
            weekStart = CreditWeeks.StartOf(week).ToString(IsoFormat),
            activeItems = owned.Count,
            weeklyPrizes = new[]
            {
                _cfg.GetCVar(SoyuzCreditsCCVars.WeeklyPrize1),
                _cfg.GetCVar(SoyuzCreditsCCVars.WeeklyPrize2),
                _cfg.GetCVar(SoyuzCreditsCCVars.WeeklyPrize3),
            },
        });
    }

    private async Task InventoryAsync(IStatusHandlerContext context)
    {
        var discordId = HttpUtility.ParseQueryString(context.Url.Query)["discordId"] ?? "";
        if (!ValidDiscordId(discordId))
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (await _links.FindUserAsync(discordId) is not { } user)
        {
            await context.RespondJsonAsync(new { error = "not_linked" }, HttpStatusCode.NotFound);
            return;
        }

        if (!_limiter.TryAcquire(user, CreditRateKind.Browse))
        {
            await context.RespondJsonAsync(new { error = "rate_limited" }, (HttpStatusCode) 429);
            return;
        }

        var now = DateTime.UtcNow;
        var owned = await _repo.GetOwnedAsync(user);
        var items = new List<object>();

        foreach (var (id, info) in owned.OrderBy(o => o.Value.ExpiresAt ?? DateTime.MaxValue))
        {
            var known = _proto.TryIndex<CreditProductPrototype>(id, out var product);
            var category = known && product!.Category is { } c && _proto.TryIndex(c, out var cat) ? Loc.GetString(cat.Name) : null;

            items.Add(new
            {
                id,
                name = known ? Loc.GetString(product!.Name) : id,
                category,
                type = known ? product!.ProductType.ToString() : null,
                permanent = info.ExpiresAt == null,
                expiresAt = info.ExpiresAt?.ToString(IsoFormat),
                equipped = info.Equipped || (known && product!.Permanent),
                autoRenew = info.AutoRenew,
                renewable = known && product!.DurationDays is > 0 && info.ExpiresAt != null,
                renewPrice = known && product!.DurationDays is > 0 ? CreditShopRules.EffectivePrice(product, now) : (int?) null,
            });
        }

        await context.RespondJsonAsync(new { items });
    }

    private async Task AutoRenewAsync(IStatusHandlerContext context)
    {
        var req = await context.RequestBodyJsonAsync<AutoRenewRequest>();
        if (req == null || !ValidDiscordId(req.DiscordId) || string.IsNullOrWhiteSpace(req.ProductId))
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (await _links.FindUserAsync(req.DiscordId) is not { } user)
        {
            await context.RespondJsonAsync(new { error = "not_linked" }, HttpStatusCode.NotFound);
            return;
        }

        if (!_limiter.TryAcquire(user, CreditRateKind.Shop))
        {
            await context.RespondJsonAsync(new { error = "rate_limited" }, (HttpStatusCode) 429);
            return;
        }

        var result = await _shop.SetAutoRenewAsync(user, req.ProductId.Trim(), req.Enabled);
        await context.RespondJsonAsync(new { result = result.ToString() },
            result == AutoRenewResult.Ok ? HttpStatusCode.OK : HttpStatusCode.BadRequest);
    }

    private async Task EventsAsync(IStatusHandlerContext context)
    {
        var after = long.TryParse(HttpUtility.ParseQueryString(context.Url.Query)["after"], out var a) ? Math.Max(0, a) : 0;
        var list = _events.After(after, 100);

        var discord = await _repo.GetDiscordIdsAsync(list.Select(e => e.UserId).Distinct().ToList());

        var items = new List<object>();
        foreach (var e in list)
        {
            var linked = discord.TryGetValue(e.UserId, out var discordId);
            if (!linked && e.Kind != CreditEventKind.RecordBroken)
                continue;

            items.Add(new
            {
                id = e.Id,
                kind = e.Kind.ToString(),
                discordId,
                username = e.Kind is CreditEventKind.WeeklyPrize or CreditEventKind.RecordBroken && e.UserId != Guid.Empty
                    ? await NameOfAsync(e.UserId)
                    : null,
                productId = e.ProductId,
                productName = e.ProductName,
                amount = e.Amount,
                expiresAt = e.ExpiresAt?.ToString(IsoFormat),
                place = e.Place,
                hours = e.Hours,
                reason = e.Reason,
                roundId = e.RoundId,
                text = e.Text,
            });
        }

        var last = list.Count > 0 ? list[^1].Id : after;
        await context.RespondJsonAsync(new { last, items });
    }

    private async Task PromoListAsync(IStatusHandlerContext context)
    {
        var take = int.TryParse(HttpUtility.ParseQueryString(context.Url.Query)["take"], out var t) ? Math.Clamp(t, 1, 25) : 15;
        var list = await _promos.ListAsync(take);

        await context.RespondJsonAsync(new { promos = list.Select(PromoJson).ToList() });
    }

    private async Task PromoInfoAsync(IStatusHandlerContext context)
    {
        var code = (HttpUtility.ParseQueryString(context.Url.Query)["code"] ?? "").Trim();
        if (code.Length == 0 || code.Length > 64)
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (await _promos.GetAsync(code) is not { } promo)
        {
            await context.RespondJsonAsync(new { error = "not_found" }, HttpStatusCode.NotFound);
            return;
        }

        var uses = await _promos.GetUsesAsync(promo.Code, 25);
        var discord = await _repo.GetDiscordIdsAsync(uses.Select(u => u.UserId).Distinct().ToList());

        var users = new List<object>();
        foreach (var u in uses)
        {
            users.Add(new
            {
                username = await NameOfAsync(u.UserId),
                discordId = discord.GetValueOrDefault(u.UserId),
                usedAt = u.UsedAt.ToString(IsoFormat),
            });
        }

        await context.RespondJsonAsync(new { promo = PromoJson(promo), uses = users });
    }

    private async Task PromoDisableAsync(IStatusHandlerContext context)
    {
        var req = await context.RequestBodyJsonAsync<PromoDisableRequest>();
        if (req == null || string.IsNullOrWhiteSpace(req.Code))
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        var result = await _promos.SetDisabledAsync(req.Code.Trim(), req.Disabled ?? true, null);
        if (result == PromoResult.Ok)
            Log.Info($"API: промокод {req.Code.Trim().ToUpperInvariant()} {(req.Disabled ?? true ? "отключён" : "включён")} ({req.Actor ?? "не указано"})");

        await context.RespondJsonAsync(new { result = result.ToString() },
            result == PromoResult.Ok ? HttpStatusCode.OK : HttpStatusCode.NotFound);
    }

    private object PromoJson(PromoInfo p) => new
    {
        code = p.Code,
        credits = p.Credits,
        productId = p.ProductId,
        productName = p.ProductId != null && _proto.TryIndex<CreditProductPrototype>(p.ProductId, out var product)
            ? Loc.GetString(product.Name)
            : p.ProductId,
        maxUses = p.MaxUses,
        uses = p.Uses,
        expiresAt = p.ExpiresAt?.ToString(IsoFormat),
        disabled = p.Disabled,
        createdAt = p.CreatedAt.ToString(IsoFormat),
    };

    private async Task StatsDailyAsync(IStatusHandlerContext context)
    {
        var days = int.TryParse(HttpUtility.ParseQueryString(context.Url.Query)["days"], out var d) ? Math.Clamp(d, 1, 90) : 14;

        var first = DateTime.UtcNow.Date.AddDays(-(days - 1));
        var rows = (await _repo.GetEconomyDailyAsync(first)).ToDictionary(r => r.Day.Date);

        var list = new List<object>();
        for (var i = 0; i < days; i++)
        {
            var day = first.AddDays(i);
            rows.TryGetValue(day, out var row);
            list.Add(new { date = day.ToString("yyyy-MM-dd"), issued = row?.Issued ?? 0L, spent = row?.Spent ?? 0L });
        }

        await context.RespondJsonAsync(new { days, items = list });
    }

    private async Task<bool> HandlePublicAsync(IStatusHandlerContext context, HttpMethod method, string route)
    {
        if (!_cfg.GetCVar(SoyuzCreditsCCVars.PublicApi))
            return false;

        context.ResponseHeaders["Access-Control-Allow-Origin"] = _cfg.GetCVar(SoyuzCreditsCCVars.PublicApiOrigin);
        context.ResponseHeaders["Cache-Control"] = "public, max-age=30";

        if (_cfg.GetCVar(SoyuzCreditsCCVars.Frozen))
        {
            await context.RespondJsonAsync(new { error = "frozen" }, HttpStatusCode.ServiceUnavailable);
            return true;
        }

        if (method != HttpMethod.Get)
        {
            await context.RespondJsonAsync(new { error = "not_found" }, HttpStatusCode.NotFound);
            return true;
        }

        try
        {
            object? body = null;
            await OnMainThread(async () =>
            {
                body = route switch
                {
                    "public/shop" => await PublicShopAsync(),
                    "public/top" => await PublicTopAsync(),
                    "public/honor" => await CachedAsync("honor", TopCacheTime, BuildHonorAsync),
                    "public/achievements" => await CachedAsync("achievements", TimeSpan.FromMinutes(5), BuildCatalogAsync),
                    "public/chronicle" => await CachedAsync("chronicle", TopCacheTime, () => BuildChronicleAsync(60)),
                    "public/online" => await CachedAsync("online", TimeSpan.FromMinutes(5), () => BuildOnlineAsync(14)),
                    _ => null,
                };
            });

            if (body == null)
                await context.RespondJsonAsync(new { error = "not_found" }, HttpStatusCode.NotFound);
            else
                await context.RespondJsonAsync(body);
        }
        catch (Exception e)
        {
            Log.Error($"Публичный API Кредитов: {e}");
            await context.RespondJsonAsync(new { error = "internal_error" }, HttpStatusCode.InternalServerError);
        }

        return true;
    }

    private async Task<object> PublicShopAsync()
    {
        if (_publicShop != null && DateTime.UtcNow - _publicShopAt < TopCacheTime)
            return _publicShop;

        var now = DateTime.UtcNow;
        var sold = await _repo.GetSoldCountsAsync();

        var categories = _proto.EnumeratePrototypes<CreditCategoryPrototype>()
            .OrderBy(c => c.Priority).ThenBy(c => c.ID)
            .Select(c => new { id = c.ID, name = Loc.GetString(c.Name), description = c.Description == null ? null : Loc.GetString(c.Description) })
            .ToList();

        var products = new List<object>();
        foreach (var p in _proto.EnumeratePrototypes<CreditProductPrototype>().OrderBy(p => p.Price).ThenBy(p => p.ID))
        {
            if (!CreditShopRules.IsAvailable(p, now))
                continue;

            products.Add(new
            {
                id = p.ID,
                name = Loc.GetString(p.Name),
                description = p.Description == null ? null : Loc.GetString(p.Description),
                category = p.Category?.Id,
                type = p.ProductType.ToString(),
                price = CreditShopRules.EffectivePrice(p, now),
                originalPrice = p.Price,
                discountPercent = CreditShopRules.ActiveDiscount(p, now),
                durationDays = p.DurationDays,
                permanent = p.DurationDays == null,
                stockLeft = p.Stock is { } stock ? Math.Max(0, stock - sold.GetValueOrDefault(p.ID)) : -1,
                minPlaytimeHours = p.MinPlaytimeHours,
                availableUntil = CreditShopRules.ParseUtc(p.AvailableUntil)?.ToString(IsoFormat),
            });
        }

        _publicShop = new { updatedAt = now.ToString(IsoFormat), categories, products };
        _publicShopAt = now;
        return _publicShop;
    }

    private async Task<object> PublicTopAsync()
    {
        if (_publicTop != null && DateTime.UtcNow - _publicTopAt < TopCacheTime)
            return _publicTop;

        var balances = new List<object>();
        foreach (var row in await _repo.GetTopBalancesAsync(10))
            balances.Add(new { username = await NameOfAsync(row.UserId), balance = row.Balance });

        var week = CreditWeeks.WeekOf(DateTime.UtcNow);
        var weekly = new List<object>();
        foreach (var row in await _repo.GetWeeklyTopAsync(week, 10, 60))
            weekly.Add(new { username = await NameOfAsync(row.UserId), hours = Math.Round(row.Seconds / 3600.0, 1) });

        var winners = new List<object>();
        foreach (var w in await _repo.GetWeeklyPrizesAsync(week - 1))
            winners.Add(new { place = w.Place, username = await NameOfAsync(w.UserId), hours = w.Seconds / 3600, amount = w.Amount });

        _publicTop = new
        {
            updatedAt = DateTime.UtcNow.ToString(IsoFormat),
            weekStart = CreditWeeks.StartOf(week).ToString(IsoFormat),
            weekEnd = CreditWeeks.StartOf(week + 1).ToString(IsoFormat),
            prizes = new[]
            {
                _cfg.GetCVar(SoyuzCreditsCCVars.WeeklyPrize1),
                _cfg.GetCVar(SoyuzCreditsCCVars.WeeklyPrize2),
                _cfg.GetCVar(SoyuzCreditsCCVars.WeeklyPrize3),
            },
            balances,
            weekly,
            lastWeekWinners = winners,
        };
        _publicTopAt = DateTime.UtcNow;
        return _publicTop;
    }

    private string AchievementName(CreditAchievementPrototype a) => Loc.TryGetString(a.Name, out var n) ? n : a.Name;

    private string AchievementText(CreditAchievementPrototype a) =>
        string.IsNullOrEmpty(a.Description) ? "" : Loc.TryGetString(a.Description, out var d) ? d : a.Description;

    private async Task JsonQueryAsync(IStatusHandlerContext context, string name, int def, int min, int max,
        Func<int, Task<object>> build)
    {
        var value = int.TryParse(HttpUtility.ParseQueryString(context.Url.Query)[name], out var v) ? Math.Clamp(v, min, max) : def;
        await context.RespondJsonAsync(await build(value));
    }

    private async Task<Guid?> LinkedUserAsync(IStatusHandlerContext context, string discordId, CreditRateKind kind)
    {
        if (!ValidDiscordId(discordId))
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return null;
        }

        if (await _links.FindUserAsync(discordId) is not { } user)
        {
            await context.RespondJsonAsync(new { error = "not_linked" }, HttpStatusCode.NotFound);
            return null;
        }

        if (!_limiter.TryAcquire(user, kind))
        {
            await context.RespondJsonAsync(new { error = "rate_limited" }, (HttpStatusCode) 429);
            return null;
        }

        return user;
    }

    private async Task AchievementsAsync(IStatusHandlerContext context)
    {
        var discordId = HttpUtility.ParseQueryString(context.Url.Query)["discordId"] ?? "";
        if (await LinkedUserAsync(context, discordId, CreditRateKind.Browse) is not { } user)
            return;

        var counters = await _store.GetCountersAsync(user);
        var have = (await _store.GetAchievementsAsync(user)).ToDictionary(a => a.Id, a => a.At);

        var items = new List<object>();
        foreach (var a in _proto.EnumeratePrototypes<CreditAchievementPrototype>().OrderBy(a => a.Priority).ThenBy(a => a.Threshold))
        {
            var done = have.TryGetValue(a.ID, out var at);
            if (a.Hidden && !done)
                continue;

            items.Add(new
            {
                id = a.ID,
                name = AchievementName(a),
                description = AchievementText(a),
                icon = a.Icon,
                unlocked = done,
                unlockedAt = done ? at.ToString(IsoFormat) : null,
                progress = Math.Min(CreditAchievementSystem.ValueOf(counters, a.Stat), a.Threshold),
                threshold = a.Threshold,
                reward = a.Reward,
            });
        }

        await context.RespondJsonAsync(new { unlocked = have.Count, items });
    }

    private async Task<(object[] Items, int Max, int Count)> BuildWishlistAsync(Guid user, int take)
    {
        var wishes = await _store.GetWishesAsync(user);
        var balance = await _repo.GetBalanceAsync(user);
        var perHour = Math.Max(0, _cfg.GetCVar(SoyuzCreditsCCVars.PlaytimeRewardPerHour));
        var now = DateTime.UtcNow;

        var items = new List<(long Missing, object Item)>();
        foreach (var w in wishes)
        {
            if (!_proto.TryIndex<CreditProductPrototype>(w.ProductId, out var p))
                continue;

            var price = CreditShopRules.EffectivePrice(p, now);
            var missing = Math.Max(0, price - balance);

            items.Add((missing, new
            {
                id = p.ID,
                name = Loc.GetString(p.Name),
                price,
                originalPrice = p.Price,
                discountPercent = CreditShopRules.ActiveDiscount(p, now),
                available = CreditShopRules.IsAvailable(p, now),
                balance,
                missing,
                etaHours = missing > 0 && perHour > 0 ? (int) Math.Ceiling(missing / (double) perHour) : 0,
            }));
        }

        var ordered = items.OrderBy(i => i.Missing).Take(take).Select(i => i.Item).ToArray();
        return (ordered, _cfg.GetCVar(SoyuzCreditsCCVars.WishlistMax), wishes.Count);
    }

    private async Task WishlistAsync(IStatusHandlerContext context)
    {
        var discordId = HttpUtility.ParseQueryString(context.Url.Query)["discordId"] ?? "";
        if (await LinkedUserAsync(context, discordId, CreditRateKind.Browse) is not { } user)
            return;

        var list = await BuildWishlistAsync(user, 50);
        await context.RespondJsonAsync(new { max = list.Max, count = list.Count, items = list.Items });
    }

    private async Task WishlistChangeAsync(IStatusHandlerContext context)
    {
        var req = await context.RequestBodyJsonAsync<WishlistRequest>();
        if (req == null || string.IsNullOrWhiteSpace(req.ProductId))
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (await LinkedUserAsync(context, req.DiscordId, CreditRateKind.Shop) is not { } user)
            return;

        var id = req.ProductId.Trim();
        string result;

        if (!req.Add)
        {
            result = await _store.RemoveWishAsync(user, id) ? "Ok" : "NotInList";
        }
        else if (!_proto.TryIndex<CreditProductPrototype>(id, out var product))
        {
            result = "UnknownProduct";
        }
        else if ((await _repo.GetOwnedAsync(user)).ContainsKey(product.ID))
        {
            result = "AlreadyOwned";
        }
        else
        {
            var now = DateTime.UtcNow;
            var price = CreditShopRules.EffectivePrice(product, now);
            var available = CreditShopRules.IsAvailable(product, now);
            var affordable = available && await _repo.GetBalanceAsync(user) >= price;
            var max = _cfg.GetCVar(SoyuzCreditsCCVars.WishlistMax);

            if (await _store.AddWishAsync(user, product.ID, price, available, affordable, max))
                result = "Ok";
            else
                result = (await _store.GetWishesAsync(user)).Count >= max ? "Full" : "AlreadyInList";
        }

        await context.RespondJsonAsync(new { result }, result == "Ok" ? HttpStatusCode.OK : HttpStatusCode.BadRequest);
    }

    private async Task DossierAsync(IStatusHandlerContext context)
    {
        var query = HttpUtility.ParseQueryString(context.Url.Query);
        var character = (query["character"] ?? "").Trim();

        if (character.Length > 100)
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (await LinkedUserAsync(context, query["discordId"] ?? "", CreditRateKind.Browse) is not { } user)
            return;

        if (character.Length == 0)
        {
            var list = await _store.GetCharactersAsync(user);
            await context.RespondJsonAsync(new
            {
                characters = list.Take(25).Select(c => new
                {
                    name = c.Name,
                    shifts = c.Shifts,
                    survived = c.Survived,
                    mainJob = c.MainJob,
                    lastSeen = c.LastSeen?.ToString(IsoFormat),
                    lastRound = c.LastRound,
                }),
                total = list.Count,
            });
            return;
        }

        if (await _store.GetDossierAsync(user, character) is not { } d)
        {
            await context.RespondJsonAsync(new { error = "not_found" }, HttpStatusCode.NotFound);
            return;
        }

        await context.RespondJsonAsync(new
        {
            name = d.Name,
            shifts = d.Shifts,
            survived = d.Survived,
            firstSeen = d.FirstSeen?.ToString(IsoFormat),
            lastSeen = d.LastSeen?.ToString(IsoFormat),
            jobs = d.Jobs.Select(j => new { job = j.Job, shifts = j.Shifts }),
            colleagues = d.Colleagues.Select(c => new { name = c.Character, shifts = c.Shifts }),
            recent = d.Recent.Select(r => new
            {
                roundId = r.RoundId,
                at = r.At?.ToString(IsoFormat),
                job = r.Job,
                survived = r.Survived,
                preset = r.Preset,
            }),
            badges = (await _store.GetAchievementsAsync(user))
                .Select(u => _proto.TryIndex<CreditAchievementPrototype>(u.Id, out var a) ? a : null)
                .Where(a => a != null)
                .OrderBy(a => a!.Priority)
                .Select(a => new { icon = a!.Icon, name = AchievementName(a) }),
        });
    }

    private async Task FeedbackAsync(IStatusHandlerContext context)
    {
        var req = await context.RequestBodyJsonAsync<FeedbackRequest>();
        if (req == null || req.RoundId <= 0 || req.Rating is < 0 or > 5)
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        if (await LinkedUserAsync(context, req.DiscordId, CreditRateKind.Shop) is not { } user)
            return;

        if (!await _store.WasParticipantAsync(user, req.RoundId))
        {
            await context.RespondJsonAsync(new { result = "NotParticipant" }, HttpStatusCode.BadRequest);
            return;
        }

        var comment = string.IsNullOrWhiteSpace(req.Comment) ? null : req.Comment.Trim();
        if (comment is { Length: > 300 })
            comment = comment[..300];

        string result;
        if (req.Rating > 0)
            result = await _store.SaveFeedbackAsync(user, req.RoundId, req.Rating, comment) ? "Ok" : "AlreadyRated";
        else if (comment != null)
            result = await _store.SetFeedbackCommentAsync(user, req.RoundId, comment) ? "Ok" : "NotFound";
        else
            result = "NotFound";

        await context.RespondJsonAsync(new { result }, result == "Ok" ? HttpStatusCode.OK : HttpStatusCode.BadRequest);
    }

    private async Task<object> BuildFeedbackSummaryAsync(int days)
    {
        var s = await _store.GetFeedbackSummaryAsync(DateTime.UtcNow.AddDays(-days));
        return new
        {
            days,
            count = s.Count,
            average = s.Average,
            byPreset = s.ByPreset.Select(p => new { preset = p.Preset, count = p.Count, average = p.Average }),
            comments = s.Comments.Select(c => new { roundId = c.RoundId, rating = c.Rating, comment = c.Comment, at = c.At.ToString(IsoFormat) }),
        };
    }

    private async Task ChronicleAddAsync(IStatusHandlerContext context)
    {
        var req = await context.RequestBodyJsonAsync<ChronicleRequest>();
        var title = req?.Title?.Trim() ?? "";
        var text = req?.Text?.Trim() ?? "";

        if (title.Length is 0 or > 100 || text.Length is 0 or > 800)
        {
            await context.RespondJsonAsync(new { error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        await _store.AddChronicleAsync("manual", title, text);
        Log.Info($"API: запись в летопись «{title}» ({req!.Actor ?? "не указано"})");
        await context.RespondJsonAsync(new { result = "Ok" });
    }

    private async Task<object> BuildHonorAsync()
    {
        var records = new List<object>();
        foreach (var r in (await _store.GetRecordsAsync()).OrderBy(r => Array.IndexOf(CreditRecords.All, r.Key)))
        {
            records.Add(new
            {
                key = r.Key,
                title = CreditRecords.Title(r.Key),
                value = r.Value,
                unit = CreditRecords.Unit(r.Key),
                formatted = CreditRecords.Format(r.Key, r.Value),
                holder = r.HolderId == Guid.Empty ? null : await NameOfAsync(r.HolderId),
                roundId = r.RoundId,
                setAt = r.SetAt.ToString(IsoFormat),
                note = r.Note,
            });
        }

        async Task<List<object>> Rank(IReadOnlyList<RankRow> rows, Func<long, long> value)
        {
            var list = new List<object>();
            foreach (var row in rows)
                list.Add(new { username = await NameOfAsync(row.UserId), value = value(row.Value) });
            return list;
        }

        return new
        {
            updatedAt = DateTime.UtcNow.ToString(IsoFormat),
            records,
            tops = new
            {
                hours = await Rank(await _store.TopPlaytimeAsync(10), v => v / 3600),
                rounds = await Rank(await _store.TopRoundsAsync(10), v => v),
                streak = await Rank(await _store.TopStreakAsync(10), v => v),
                achievements = await Rank(await _store.TopAchievementsAsync(10), v => v),
                prizes = await Rank(await _store.TopPrizesAsync(10), v => v),
            },
        };
    }

    private async Task<object> BuildCatalogAsync()
    {
        var holders = await _store.GetAchievementHoldersAsync();

        return new
        {
            updatedAt = DateTime.UtcNow.ToString(IsoFormat),
            items = _proto.EnumeratePrototypes<CreditAchievementPrototype>()
                .Where(a => !a.Hidden)
                .OrderBy(a => a.Priority).ThenBy(a => a.Threshold)
                .Select(a => new
                {
                    id = a.ID,
                    name = AchievementName(a),
                    description = AchievementText(a),
                    icon = a.Icon,
                    stat = a.Stat.ToString(),
                    threshold = a.Threshold,
                    holders = holders.GetValueOrDefault(a.ID),
                })
                .ToList(),
        };
    }

    private async Task<object> BuildChronicleAsync(int take)
    {
        var entries = await _store.GetChronicleAsync(take);
        return new
        {
            updatedAt = DateTime.UtcNow.ToString(IsoFormat),
            items = entries.Select(e => new { at = e.At.ToString(IsoFormat), kind = e.Kind, title = e.Title, text = e.Text, roundId = e.RoundId }),
        };
    }

    private async Task<object> BuildOnlineAsync(int days)
    {
        var samples = await _store.GetOnlineAsync(DateTime.UtcNow.AddDays(-days));

        var sum = new double[7, 24];
        var count = new int[7, 24];
        foreach (var s in samples)
        {
            var weekday = ((int) s.At.DayOfWeek + 6) % 7;
            sum[weekday, s.At.Hour] += s.Players;
            count[weekday, s.At.Hour]++;
        }

        var heatmap = new double?[7][];
        var cells = new List<(int Weekday, int Hour, double Avg, int Samples)>();
        for (var d = 0; d < 7; d++)
        {
            heatmap[d] = new double?[24];
            for (var h = 0; h < 24; h++)
            {
                if (count[d, h] == 0)
                    continue;

                var avg = Math.Round(sum[d, h] / count[d, h], 1);
                heatmap[d][h] = avg;
                cells.Add((d, h, avg, count[d, h]));
            }
        }

        var daily = samples
            .GroupBy(s => s.At.Date)
            .OrderBy(g => g.Key)
            .Select(g => new { date = g.Key.ToString("yyyy-MM-dd"), peak = g.Max(s => s.Players), average = Math.Round(g.Average(s => s.Players), 1) })
            .ToList();

        var best = cells.Where(c => c.Samples >= 3).OrderByDescending(c => c.Avg).Take(5)
            .Select(c => new { weekday = c.Weekday, hour = c.Hour, average = c.Avg })
            .ToList();

        return new
        {
            days,
            samples = samples.Count,
            now = samples.Count > 0 ? samples[^1].Players : 0,
            peak = samples.Count > 0 ? samples.Max(s => s.Players) : 0,
            average = samples.Count > 0 ? Math.Round(samples.Average(s => s.Players), 1) : 0,
            heatmap,
            daily,
            best,
        };
    }

    private async Task<object> CachedAsync(string key, TimeSpan ttl, Func<Task<object>> build)
    {
        if (_publicCache.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.At < ttl)
            return hit.Data;

        var data = await build();
        _publicCache[key] = (DateTime.UtcNow, data);
        return data;
    }

    // ---------- Служебное ----------

    private static bool IsAuthorized(IStatusHandlerContext context, string token)
    {
        if (!context.RequestHeaders.TryGetValue("Authorization", out var header))
            return false;

        var given = Encoding.UTF8.GetBytes(header.ToString());
        var expected = Encoding.UTF8.GetBytes("Bearer " + token);
        return CryptographicOperations.FixedTimeEquals(given, expected);
    }

    private static bool ValidDiscordId(string id)
    {
        if (id.Length is < 5 or > 25)
            return false;

        foreach (var c in id)
        {
            if (c is < '0' or > '9')
                return false;
        }

        return true;
    }

    private async Task<string> NameOfAsync(Guid id)
    {
        try
        {
            var data = await _locator.LookupIdAsync(new NetUserId(id));
            if (data != null)
                return data.Username;
        }
        catch
        {

        }

        return id.ToString();
    }

    private Task OnMainThread(Func<Task> action)
    {
        var tcs = new TaskCompletionSource();
        _tasks.RunOnMainThread(async () =>
        {
            try
            {
                await action();
                tcs.SetResult();
            }
            catch (Exception e)
            {
                tcs.SetException(e);
            }
        });

        return tcs.Task;
    }

    private sealed record TopRow(string Username, long Balance);

    private sealed class LinkRequest
    {
        [JsonPropertyName("discordId")] public string DiscordId { get; set; } = "";
        [JsonPropertyName("code")] public string Code { get; set; } = "";
    }

    private sealed class RedeemRequest
    {
        [JsonPropertyName("discordId")] public string DiscordId { get; set; } = "";
        [JsonPropertyName("code")] public string Code { get; set; } = "";
    }

    private sealed class WishlistRequest
    {
        [JsonPropertyName("discordId")] public string DiscordId { get; set; } = "";
        [JsonPropertyName("productId")] public string ProductId { get; set; } = "";
        [JsonPropertyName("add")] public bool Add { get; set; } = true;
    }

    private sealed class FeedbackRequest
    {
        [JsonPropertyName("discordId")] public string DiscordId { get; set; } = "";
        [JsonPropertyName("roundId")] public int RoundId { get; set; }
        [JsonPropertyName("rating")] public int Rating { get; set; }
        [JsonPropertyName("comment")] public string? Comment { get; set; }
    }

    private sealed class ChronicleRequest
    {
        [JsonPropertyName("title")] public string? Title { get; set; }
        [JsonPropertyName("text")] public string? Text { get; set; }
        [JsonPropertyName("actor")] public string? Actor { get; set; }
    }

    private sealed class AutoRenewRequest
    {
        [JsonPropertyName("discordId")] public string DiscordId { get; set; } = "";
        [JsonPropertyName("productId")] public string ProductId { get; set; } = "";
        [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    }

    private sealed class PromoDisableRequest
    {
        [JsonPropertyName("code")] public string Code { get; set; } = "";
        [JsonPropertyName("disabled")] public bool? Disabled { get; set; }
        [JsonPropertyName("actor")] public string? Actor { get; set; }
    }

    private sealed class AmountRequest
    {
        [JsonPropertyName("discordId")] public string DiscordId { get; set; } = "";
        [JsonPropertyName("amount")] public long Amount { get; set; }
        [JsonPropertyName("reason")] public string Reason { get; set; } = "";
        [JsonPropertyName("productId")] public string ProductId { get; set; } = "";
        [JsonPropertyName("actor")] public string? Actor { get; set; }
    }

    private sealed class CreatePromoRequest
    {
        [JsonPropertyName("code")] public string? Code { get; set; }
        [JsonPropertyName("credits")] public long Credits { get; set; }
        [JsonPropertyName("productId")] public string? ProductId { get; set; }
        [JsonPropertyName("maxUses")] public int? MaxUses { get; set; }
        [JsonPropertyName("expiresInDays")] public int? ExpiresInDays { get; set; }
        [JsonPropertyName("createdBy")] public string? CreatedBy { get; set; }
    }
}
