// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Linq;
using Content.Server.Administration.Managers;
using Content.Shared.Administration;
using Content.Shared.DeadSpace._Soyuz.Credits;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Content.Server.Administration;

namespace Content.Server.DeadSpace._Soyuz.Credits.Commands;

[AnyCommand]
public sealed class CreditsEmoteCommand : IConsoleCommand
{
    [Dependency] private readonly IEntitySystemManager _systems = default!;

    public string Command => "credits_emote";
    public string Description => "Использовать купленную эмоцию Советских кредитов (без аргумента — список ваших эмоций).";
    public string Help => "credits_emote [id товара]";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
        => CreditsCosmeticHelper.Use(shell, args, CreditProductType.Emote, _systems.GetEntitySystem<CreditCosmeticsSystem>(), Help);
}

[AnyCommand]
public sealed class CreditsSoundCommand : IConsoleCommand
{
    [Dependency] private readonly IEntitySystemManager _systems = default!;

    public string Command => "credits_sound";
    public string Description => "Проиграть купленный звук Советских кредитов (без аргумента — список ваших звуков).";
    public string Help => "credits_sound [id товара]";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
        => CreditsCosmeticHelper.Use(shell, args, CreditProductType.Sound, _systems.GetEntitySystem<CreditCosmeticsSystem>(), Help);
}

internal static class CreditsCosmeticHelper
{
    public static void Use(IConsoleShell shell, string[] args, CreditProductType type, CreditCosmeticsSystem system, string help)
    {
        if (shell.Player is not { } session)
        {
            shell.WriteError("Команда доступна только игроку.");
            return;
        }

        if (args.Length == 0)
        {
            var usable = system.GetUsable(session.UserId.UserId, type);
            if (usable.Count == 0)
            {
                shell.WriteLine("У вас нет надетых товаров этого вида. Купить их можно в окне sovcredits.");
                return;
            }

            foreach (var p in usable)
                shell.WriteLine($"{p.ID} — {Robust.Shared.Localization.Loc.GetString(p.Name)}");

            return;
        }

        if (args.Length != 1)
        {
            shell.WriteError($"Использование: {help}");
            return;
        }

        shell.WriteLine(system.TryUse(session, args[0], type) switch
        {
            CosmeticUseResult.Ok => "Готово.",
            CosmeticUseResult.UnknownProduct => "Такого товара нет.",
            CosmeticUseResult.NotOwned => "Товар не куплен, не надет или срок его действия истёк.",
            CosmeticUseResult.NoBody => "Для этого нужно быть в теле, а не призраком.",
            CosmeticUseResult.Cooldown => "Слишком часто. Подождите немного.",
            _ => "Кредиты временно заморожены. Попробуйте позже.",
        });
    }
}

[AnyCommand]
public sealed class CreditsSignatureCommand : IConsoleCommand
{
    [Dependency] private readonly IEntitySystemManager _systems = default!;
    [Dependency] private readonly ICreditRateLimiter _limiter = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;

    public string Command => "credits_signature";
    public string Description => "Задать подпись, которая появится в итогах раунда (нужна купленная «Подпись в конце раунда»). Без текста — убрать подпись.";
    public string Help => "credits_signature <текст> | credits_signature";

    public async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        try
        {
            if (shell.Player is not { } session)
            {
                shell.WriteError("Команда доступна только игроку.");
                return;
            }

            if (!_limiter.TryAcquire(session.UserId.UserId, CreditRateKind.Code))
            {
                shell.WriteError("Слишком часто. Подождите немного.");
                return;
            }

            var (result, clean) = await _systems.GetEntitySystem<CreditCosmeticsSystem>().SetSignatureAsync(session, argStr);
            var max = _cfg.GetCVar(SoyuzCreditsCCVars.SignatureMaxLength);

            shell.WriteLine(result switch
            {
                SignatureResult.Ok => $"Подпись сохранена: {clean}",
                SignatureResult.Cleared => "Подпись убрана.",
                SignatureResult.NotOwned => "У вас нет действующей покупки «Подпись в конце раунда».",
                SignatureResult.Empty => "Подпись пуста.",
                SignatureResult.TooLong => $"Слишком длинно: не больше {max} символов.",
                SignatureResult.BadChars => "В подписи есть недопустимые символы.",
                SignatureResult.Link => "Ссылки и приглашения в подписи запрещены.",
                SignatureResult.Banned => "Подпись содержит запрещённые слова.",
                SignatureResult.Spam => "Слишком много одинаковых символов подряд.",
                _ => "Кредиты временно заморожены. Попробуйте позже.",
            });
        }
        catch (Exception e)
        {
            shell.WriteError($"Ошибка: {e.Message}");
        }
    }
}

[AdminCommand(AdminFlags.Server)]
public sealed class CreditsSignatureClearCommand : IConsoleCommand
{
    [Dependency] private readonly IEntitySystemManager _systems = default!;
    [Dependency] private readonly Content.Server.Administration.IPlayerLocator _locator = default!;

    public string Command => "credits_signature_clear";
    public string Description => "Убрать подпись игрока в итогах раунда (модерация).";
    public string Help => "credits_signature_clear <ник или UserId>";

    public async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        try
        {
            if (args.Length != 1)
            {
                shell.WriteError($"Использование: {Help}");
                return;
            }

            var located = await _locator.LookupIdByNameOrIdAsync(args[0]);
            if (located == null)
            {
                shell.WriteError("Игрок не найден.");
                return;
            }

            var cleared = await _systems.GetEntitySystem<CreditCosmeticsSystem>().ClearSignatureAsync(located.UserId.UserId);
            shell.WriteLine(cleared ? "Подпись убрана." : "У игрока не было подписи.");
        }
        catch (Exception e)
        {
            shell.WriteError($"Ошибка: {e.Message}");
        }
    }
}

[AnyCommand]
public sealed class CreditsAutoRenewCommand : IConsoleCommand
{
    [Dependency] private readonly IShopService _shop = default!;
    [Dependency] private readonly ICreditRateLimiter _limiter = default!;

    public string Command => "credits_autorenew";
    public string Description => "Включить или выключить автопродление купленного временного товара.";
    public string Help => "credits_autorenew <id товара> <on|off>";

    public async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        try
        {
            if (shell.Player is not { } session)
            {
                shell.WriteError("Команда доступна только игроку.");
                return;
            }

            if (args.Length != 2 || args[1] is not ("on" or "off"))
            {
                shell.WriteError($"Использование: {Help}");
                return;
            }

            var user = session.UserId.UserId;
            if (!_limiter.TryAcquire(user, CreditRateKind.Shop))
            {
                shell.WriteError("Слишком часто. Подождите немного.");
                return;
            }

            var on = args[1] == "on";
            shell.WriteLine(await _shop.SetAutoRenewAsync(user, args[0], on) switch
            {
                AutoRenewResult.Ok => on
                    ? "Автопродление включено: товар продлится сам, когда останется мало времени и хватит баланса."
                    : "Автопродление выключено.",
                AutoRenewResult.UnknownProduct => "Такого товара нет.",
                AutoRenewResult.NotOwned => "Товар не куплен или срок его действия истёк.",
                AutoRenewResult.NotRenewable => "У этого товара нет срока, продлевать нечего.",
                _ => "Автопродление сейчас выключено на сервере.",
            });
        }
        catch (Exception e)
        {
            shell.WriteError($"Ошибка: {e.Message}");
        }
    }
}

[AdminCommand(AdminFlags.Server)]
public sealed class CreditsFreezeCommand : IConsoleCommand
{
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IAdminManager _admin = default!;

    public string Command => "credits_freeze";
    public string Description => "Аварийная заморозка Советских кредитов: блокирует покупки, выдачи и API.";
    public string Help => "credits_freeze [on|off]  (без аргумента — показать состояние)";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var frozen = _cfg.GetCVar(SoyuzCreditsCCVars.Frozen);

        if (args.Length == 0)
        {
            shell.WriteLine(frozen ? "Кредиты ЗАМОРОЖЕНЫ." : "Кредиты работают в обычном режиме.");
            return;
        }

        if (args.Length != 1 || args[0] is not ("on" or "off"))
        {
            shell.WriteError($"Использование: {Help}");
            return;
        }

        if (args[0] == "off" && shell.Player is { } session && !_admin.HasAdminFlag(session, AdminFlags.Host))
        {
            shell.WriteError("Снять заморозку может только Host или консоль сервера.");
            return;
        }

        _cfg.SetCVar(SoyuzCreditsCCVars.Frozen, args[0] == "on");
        shell.WriteLine(args[0] == "on"
            ? "Кредиты ЗАМОРОЖЕНЫ: покупки, выдачи и API остановлены."
            : "Заморозка снята.");
    }
}
