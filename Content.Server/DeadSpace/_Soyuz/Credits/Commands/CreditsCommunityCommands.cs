// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Linq;
using Content.Shared.Administration;
using Content.Shared.DeadSpace._Soyuz.Credits;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Server.DeadSpace._Soyuz.Credits.Commands;

[AnyCommand]
public sealed class CreditsAchievementsCommand : IConsoleCommand
{
    [Dependency] private readonly IEntitySystemManager _systems = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;

    public string Command => "credits_achievements";
    public string Description => "Ваши достижения и значки Советских кредитов.";
    public string Help => "credits_achievements";

    public async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        try
        {
            if (shell.Player is not { } session)
            {
                shell.WriteError("Команда доступна только игроку.");
                return;
            }

            var store = _systems.GetEntitySystem<CreditCommunityStore>();
            var user = session.UserId.UserId;
            var counters = await store.GetCountersAsync(user);
            var have = (await store.GetAchievementsAsync(user)).Select(a => a.Id).ToHashSet();

            foreach (var a in _proto.EnumeratePrototypes<CreditAchievementPrototype>().OrderBy(a => a.Priority).ThenBy(a => a.Threshold))
            {
                var done = have.Contains(a.ID);
                if (a.Hidden && !done)
                    continue;

                var name = Loc.TryGetString(a.Name, out var n) ? n : a.Name;
                var progress = Math.Min(CreditAchievementSystem.ValueOf(counters, a.Stat), a.Threshold);
                shell.WriteLine(done ? $"{a.Icon} {name}: получено" : $"▫ {name}: {progress}/{a.Threshold}");
            }

            shell.WriteLine($"Получено: {have.Count}.");
        }
        catch (Exception e)
        {
            shell.WriteError($"Ошибка: {e.Message}");
        }
    }
}

[AnyCommand]
public sealed class CreditsStreakCommand : IConsoleCommand
{
    [Dependency] private readonly IEntitySystemManager _systems = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;

    public string Command => "credits_streak";
    public string Description => "Ваша серия заходов подряд.";
    public string Help => "credits_streak";

    public async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        try
        {
            if (shell.Player is not { } session)
            {
                shell.WriteError("Команда доступна только игроку.");
                return;
            }

            var day = CreditWeeks.DayOf(DateTime.UtcNow, _cfg.GetCVar(SoyuzCreditsCCVars.StreakUtcOffsetHours));
            var s = await _systems.GetEntitySystem<CreditCommunityStore>().GetStreakAsync(session.UserId.UserId, day);
            var need = Math.Max(1, _cfg.GetCVar(SoyuzCreditsCCVars.StreakMinMinutes));

            shell.WriteLine($"Серия: {s.Current} дн. подряд, лучшая: {s.Best} дн.");
            shell.WriteLine(s.CountedToday
                ? "Сегодняшний день уже засчитан."
                : $"Сегодня наиграно {s.TodaySeconds / 60} из {need} мин.{(s.AtRisk ? " Серия сгорит, если не доиграть до конца дня." : "")}");
        }
        catch (Exception e)
        {
            shell.WriteError($"Ошибка: {e.Message}");
        }
    }
}

[AnyCommand]
public sealed class CreditsWishCommand : IConsoleCommand
{
    [Dependency] private readonly IEntitySystemManager _systems = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly ICreditRepository _repo = default!;
    [Dependency] private readonly ICreditRateLimiter _limiter = default!;

    public string Command => "credits_wish";
    public string Description => "Список желаемого: сообщим, когда товар подешевеет, вернётся в продажу или вы накопите нужную сумму.";
    public string Help => "credits_wish list | credits_wish add <id товара> | credits_wish remove <id товара>";

    public async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        try
        {
            if (shell.Player is not { } session)
            {
                shell.WriteError("Команда доступна только игроку.");
                return;
            }

            var user = session.UserId.UserId;
            var store = _systems.GetEntitySystem<CreditCommunityStore>();

            if (args.Length == 0 || args[0] == "list")
            {
                var wishes = await store.GetWishesAsync(user);
                if (wishes.Count == 0)
                {
                    shell.WriteLine("Список пуст. Добавить товар: credits_wish add <id>.");
                    return;
                }

                var balance = await _repo.GetBalanceAsync(user);
                var now = DateTime.UtcNow;
                foreach (var w in wishes)
                {
                    if (!_proto.TryIndex<CreditProductPrototype>(w.ProductId, out var p))
                        continue;

                    var price = CreditShopRules.EffectivePrice(p, now);
                    var missing = Math.Max(0, price - balance);
                    shell.WriteLine($"{w.ProductId}: {Loc.GetString(p.Name)}, {price} кр., " +
                                    (missing == 0 ? "хватает баланса" : $"не хватает {missing} кр."));
                }

                return;
            }

            if (args.Length != 2 || args[0] is not ("add" or "remove"))
            {
                shell.WriteError($"Использование: {Help}");
                return;
            }

            if (!_limiter.TryAcquire(user, CreditRateKind.Shop))
            {
                shell.WriteError("Слишком часто. Подождите немного.");
                return;
            }

            if (args[0] == "remove")
            {
                shell.WriteLine(await store.RemoveWishAsync(user, args[1]) ? "Убрано из списка." : "Этого товара нет в списке.");
                return;
            }

            if (!_proto.TryIndex<CreditProductPrototype>(args[1], out var product))
            {
                shell.WriteError("Такого товара нет.");
                return;
            }

            if ((await _repo.GetOwnedAsync(user)).ContainsKey(product.ID))
            {
                shell.WriteError("Этот товар у вас уже есть.");
                return;
            }

            var t = DateTime.UtcNow;
            var cost = CreditShopRules.EffectivePrice(product, t);
            var available = CreditShopRules.IsAvailable(product, t);
            var max = _cfg.GetCVar(SoyuzCreditsCCVars.WishlistMax);

            shell.WriteLine(await store.AddWishAsync(user, product.ID, cost, available,
                available && await _repo.GetBalanceAsync(user) >= cost, max)
                ? "Добавлено. Сообщим, когда товар подешевеет, вернётся в продажу или вы накопите на него."
                : $"Не добавлено: товар уже в списке или список полон (до {max}).");
        }
        catch (Exception e)
        {
            shell.WriteError($"Ошибка: {e.Message}");
        }
    }
}

[AnyCommand]
public sealed class CreditsDossierCommand : IConsoleCommand
{
    [Dependency] private readonly IEntitySystemManager _systems = default!;

    public string Command => "credits_dossier";
    public string Description => "Личное дело вашего персонажа: смены, должности, с кем служили (без аргумента — список персонажей).";
    public string Help => "credits_dossier [имя персонажа]";

    public async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        try
        {
            if (shell.Player is not { } session)
            {
                shell.WriteError("Команда доступна только игроку.");
                return;
            }

            var store = _systems.GetEntitySystem<CreditCommunityStore>();
            var user = session.UserId.UserId;

            if (string.IsNullOrWhiteSpace(argStr))
            {
                var list = await store.GetCharactersAsync(user);
                if (list.Count == 0)
                {
                    shell.WriteLine("Сыгранных смен пока нет.");
                    return;
                }

                foreach (var c in list.Take(25))
                    shell.WriteLine($"{c.Name}: смен {c.Shifts}{(c.MainJob != null ? $", чаще всего {c.MainJob}" : "")}");

                return;
            }

            if (await store.GetDossierAsync(user, argStr) is not { } d)
            {
                shell.WriteError("Персонаж не найден среди ваших.");
                return;
            }

            shell.WriteLine($"Личное дело: {d.Name}. Смен: {d.Shifts}, дожил до конца раунда: {d.Survived}.");
            if (d.Jobs.Count > 0)
                shell.WriteLine("Должности: " + string.Join(", ", d.Jobs.Select(j => $"{j.Job} ({j.Shifts})")));
            if (d.Colleagues.Count > 0)
                shell.WriteLine("Чаще всего служил с: " + string.Join(", ", d.Colleagues.Select(c => $"{c.Character} ({c.Shifts})")));
        }
        catch (Exception e)
        {
            shell.WriteError($"Ошибка: {e.Message}");
        }
    }
}
