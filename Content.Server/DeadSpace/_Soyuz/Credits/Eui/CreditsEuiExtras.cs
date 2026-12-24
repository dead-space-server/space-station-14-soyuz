// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Shared.DeadSpace._Soyuz.Credits;
using Content.Shared.Eui;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Network;

namespace Content.Server.DeadSpace._Soyuz.Credits.Eui;

public sealed partial class CreditsEui
{
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IPlayerLocator _locator = default!;

    private string? _character;
    private readonly Dictionary<Guid, string> _names = new();

    private async Task SoyuzHandleExtraAsync(Guid user, EuiMessageBase msg)
    {
        var cosmetics = _systems.GetEntitySystem<CreditCosmeticsSystem>();

        switch (msg)
        {
            case SoyuzCreditsCharacterMessage c:
                _character = c.Name;
                break;

            case SoyuzCreditsUseMessage use:
                if (!_proto.TryIndex<CreditProductPrototype>(use.ProductId, out var used))
                    break;

                var result = cosmetics.TryUse(Player, used.ID, used.ProductType);
                _notice = Loc.GetString($"credits-ui-use-{result.ToString().ToLowerInvariant()}");
                break;

            case SoyuzCreditsSignatureMessage sig:
                var (signature, _) = await cosmetics.SetSignatureAsync(Player, sig.Text);
                _notice = Loc.GetString($"credits-ui-signature-{signature.ToString().ToLowerInvariant()}");
                break;

            case SoyuzCreditsWishMessage wish:
                await SoyuzChangeWishAsync(user, wish);
                break;
        }
    }

    private async Task SoyuzChangeWishAsync(Guid user, SoyuzCreditsWishMessage msg)
    {
        var store = _systems.GetEntitySystem<CreditCommunityStore>();

        if (!msg.Add)
        {
            await store.RemoveWishAsync(user, msg.ProductId);
            _notice = Loc.GetString("credits-ui-wish-removed");
            return;
        }

        if (!_proto.TryIndex<CreditProductPrototype>(msg.ProductId, out var product)
            || (await _repo.GetOwnedAsync(user)).ContainsKey(product.ID))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var price = CreditShopRules.EffectivePrice(product, now);
        var available = CreditShopRules.IsAvailable(product, now);
        var affordable = available && await _repo.GetBalanceAsync(user) >= price;
        var added = await store.AddWishAsync(user, product.ID, price, available, affordable,
            _cfg.GetCVar(SoyuzCreditsCCVars.WishlistMax));

        _notice = Loc.GetString(added ? "credits-ui-wish-added" : "credits-ui-wish-full");
    }

    private string SoyuzText(string key) => Loc.TryGetString(key, out var text) ? text : key;

    private async Task<string> SoyuzNameAsync(Guid id)
    {
        if (_names.TryGetValue(id, out var cached))
            return cached;

        var data = await _locator.LookupIdAsync(new NetUserId(id));
        return _names[id] = data?.Username ?? "?";
    }

    private async Task SoyuzFillExtrasAsync(CreditsEuiState state, Guid user, long balance)
    {
        var store = _systems.GetEntitySystem<CreditCommunityStore>();
        var cosmetics = _systems.GetEntitySystem<CreditCosmeticsSystem>();
        var extras = state.Extras;
        var now = DateTime.UtcNow;

        foreach (var p in cosmetics.GetUsable(user, CreditProductType.Emote))
            extras.Emotes.Add(new SoyuzCreditRowDto { Id = p.ID, Title = SoyuzText(p.Name) });

        foreach (var p in cosmetics.GetUsable(user, CreditProductType.Sound))
            extras.Sounds.Add(new SoyuzCreditRowDto { Id = p.ID, Title = SoyuzText(p.Name) });

        extras.HasSignature = state.Products.Any(d => d.Owned
            && _proto.TryIndex<CreditProductPrototype>(d.Id, out var p)
            && p.ProductType == CreditProductType.Signature);

        foreach (var wish in await store.GetWishesAsync(user))
        {
            if (!_proto.TryIndex<CreditProductPrototype>(wish.ProductId, out var p))
                continue;

            var price = CreditShopRules.EffectivePrice(p, now);
            var missing = Math.Max(0, price - balance);
            extras.Wishes.Add(new SoyuzCreditRowDto
            {
                Id = p.ID,
                Title = SoyuzText(p.Name),
                Text = missing == 0
                    ? Loc.GetString("credits-ui-wish-enough")
                    : Loc.GetString("credits-ui-wish-missing", ("amount", missing)),
                Value = Loc.GetString("credits-ui-price", ("amount", price)),
                Highlight = missing == 0,
                Progress = price <= 0 ? 1f : Math.Clamp((float) balance / price, 0f, 1f),
            });

            foreach (var dto in state.Products)
            {
                if (dto.Id == p.ID)
                    dto.Wished = true;
            }
        }

        var counters = await store.GetCountersAsync(user);
        var unlocked = (await store.GetAchievementsAsync(user)).Select(a => a.Id).ToHashSet();

        foreach (var a in _proto.EnumeratePrototypes<CreditAchievementPrototype>().OrderBy(a => a.Priority))
        {
            var done = unlocked.Contains(a.ID);
            if (a.Hidden && !done)
                continue;

            extras.Achievements.Add(new SoyuzCreditRowDto
            {
                Title = $"{a.Icon} {SoyuzText(a.Name)}",
                Text = string.IsNullOrEmpty(a.Description) ? "" : SoyuzText(a.Description),
                Value = done
                    ? Loc.GetString("credits-ui-done")
                    : $"{Math.Min(CreditAchievementSystem.ValueOf(counters, a.Stat), a.Threshold)}/{a.Threshold}",
                Highlight = done,
                Progress = done || a.Threshold <= 0
                    ? 1f
                    : Math.Clamp((float) CreditAchievementSystem.ValueOf(counters, a.Stat) / a.Threshold, 0f, 1f),
            });
        }

        var day = CreditWeeks.DayOf(now, _cfg.GetCVar(SoyuzCreditsCCVars.StreakUtcOffsetHours));
        var streak = await store.GetStreakAsync(user, day);
        extras.Streak = Loc.GetString("credits-ui-streak", ("current", streak.Current), ("best", streak.Best));

        foreach (var record in await store.GetRecordsAsync())
        {
            extras.Records.Add(new SoyuzCreditRowDto
            {
                Title = CreditRecords.Title(record.Key),
                Text = record.HolderId == Guid.Empty ? "" : await SoyuzNameAsync(record.HolderId),
                Value = CreditRecords.Format(record.Key, record.Value),
                Highlight = record.HolderId == user,
            });
        }

        await SoyuzFillDossierAsync(extras, store, user);
    }

    private async Task SoyuzFillDossierAsync(SoyuzCreditExtrasDto extras, CreditCommunityStore store, Guid user)
    {
        var characters = await store.GetCharactersAsync(user);

        // Текущая смена попадает в БД только в конце раунда, поэтому берём её из трекера
        var tracker = _systems.GetEntitySystem<CreditRoundTrackerSystem>();
        var playing = tracker.SoyuzTryGetCurrentShift(user, out var current, out var job);

        var names = characters.Select(c => c.Name).Take(25).ToList();
        if (playing && !names.Contains(current, StringComparer.OrdinalIgnoreCase))
            names.Insert(0, current);

        _character ??= names.FirstOrDefault();

        foreach (var name in names)
            extras.Characters.Add(new SoyuzCreditRowDto { Id = name, Title = name, Highlight = name == _character });

        if (_character == null)
            return;

        if (playing && string.Equals(current, _character, StringComparison.OrdinalIgnoreCase))
        {
            extras.Dossier.Add(new SoyuzCreditRowDto
            {
                Title = Loc.GetString("credits-ui-dossier-current"),
                Value = job ?? "—",
                Highlight = true,
            });
        }

        if (await store.GetDossierAsync(user, _character) is not { } d)
            return;

        extras.Dossier.Add(new SoyuzCreditRowDto
        {
            Title = Loc.GetString("credits-ui-dossier-total"),
            Text = Loc.GetString("credits-ui-dossier-survived", ("count", d.Survived)),
            Value = d.Shifts.ToString(),
        });

        foreach (var j in d.Jobs)
            extras.Dossier.Add(new SoyuzCreditRowDto { Title = j.Job, Text = Loc.GetString("credits-ui-dossier-job"), Value = j.Shifts.ToString() });

        foreach (var c in d.Colleagues)
            extras.Dossier.Add(new SoyuzCreditRowDto { Title = c.Character, Text = Loc.GetString("credits-ui-dossier-colleague"), Value = c.Shifts.ToString() });

        foreach (var shift in d.Recent)
        {
            extras.Dossier.Add(new SoyuzCreditRowDto
            {
                Title = Loc.GetString("credits-ui-dossier-round", ("round", shift.RoundId)),
                Text = $"{shift.Job ?? "—"}, {shift.Preset ?? "—"}",
                Value = shift.At?.ToString("dd.MM.yyyy") ?? "",
                Highlight = shift.Survived,
            });
        }
    }
}
