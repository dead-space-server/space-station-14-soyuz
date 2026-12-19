// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Shared.Chat;
using Content.Shared.DeadSpace._Soyuz.Credits;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Robust.Server.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.DeadSpace._Soyuz.Credits;

public enum CosmeticUseResult { Ok, UnknownProduct, NotOwned, NoBody, Cooldown, Frozen }

public sealed class CreditCosmeticsSystem : EntitySystem
{
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly ICreditPerkCache _perks = default!;
    [Dependency] private readonly ICreditRepository _repo = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly ChatSystem _chat = default!;

    private const int MaxRoundEndSignatures = 20;

    private readonly Dictionary<Guid, TimeSpan> _nextUse = new();

    private readonly Dictionary<Guid, (string Name, string Text, DateTime? Expires)> _signatures = new();
    private readonly object _signatureLock = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<RoundEndTextAppendEvent>(OnRoundEndText);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => OnRoundRestart());

        _players.PlayerStatusChanged += OnPlayerStatus;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatus;
    }

    private void OnPlayerAttached(PlayerAttachedEvent ev)
    {
        if (!HasComp<GhostComponent>(ev.Entity))
            return;

        var user = ev.Player.UserId.UserId;

        foreach (var id in _perks.GetActiveEquippedProducts(user))
        {
            if (!_proto.TryIndex<CreditProductPrototype>(id, out var product)
                || product.ProductType != CreditProductType.GhostSkin
                || string.IsNullOrEmpty(product.GhostRsi)
                || string.IsNullOrEmpty(product.GhostState))
            {
                continue;
            }

            var skin = EnsureComp<CreditGhostSkinComponent>(ev.Entity);
            skin.Rsi = new ResPath(product.GhostRsi);
            skin.State = product.GhostState;
            Dirty(ev.Entity, skin);
            return;
        }
    }

    public IReadOnlyList<CreditProductPrototype> GetUsable(Guid user, CreditProductType type)
    {
        var result = new List<CreditProductPrototype>();
        foreach (var id in _perks.GetActiveEquippedProducts(user))
        {
            if (_proto.TryIndex<CreditProductPrototype>(id, out var product) && product.ProductType == type)
                result.Add(product);
        }

        return result;
    }

    public CosmeticUseResult TryUse(ICommonSession session, string productId, CreditProductType type)
    {
        if (_cfg.GetCVar(SoyuzCreditsCCVars.Frozen))
            return CosmeticUseResult.Frozen;

        if (!_proto.TryIndex<CreditProductPrototype>(productId, out var product) || product.ProductType != type)
            return CosmeticUseResult.UnknownProduct;

        var user = session.UserId.UserId;
        if (!_perks.GetActiveEquippedProducts(user).Contains(product.ID))
            return CosmeticUseResult.NotOwned;

        if (session.AttachedEntity is not { } body || HasComp<GhostComponent>(body))
            return CosmeticUseResult.NoBody;

        var now = _timing.CurTime;
        if (_nextUse.TryGetValue(user, out var next) && now < next)
            return CosmeticUseResult.Cooldown;

        _nextUse[user] = now + TimeSpan.FromSeconds(Math.Max(1, _cfg.GetCVar(SoyuzCreditsCCVars.CosmeticCooldown)));

        if (type == CreditProductType.Emote && product.EmoteText is { } emoteText)
        {
            _chat.TrySendInGameICMessage(body, Loc.GetString(emoteText), InGameICChatType.Emote, hideChat: false);
        }

        if (product.Sound is { } sound)
            _audio.PlayPvs(sound, body);

        return CosmeticUseResult.Ok;
    }

    public async Task<(SignatureResult Result, string Clean)> SetSignatureAsync(ICommonSession session, string? text)
    {
        if (_cfg.GetCVar(SoyuzCreditsCCVars.Frozen))
            return (SignatureResult.Frozen, string.Empty);

        var user = session.UserId.UserId;
        var owned = await _repo.GetOwnedAsync(user);
        var product = _proto.EnumeratePrototypes<CreditProductPrototype>()
            .FirstOrDefault(p => p.ProductType == CreditProductType.Signature && owned.ContainsKey(p.ID));

        if (product == null)
            return (SignatureResult.NotOwned, string.Empty);

        if (string.IsNullOrWhiteSpace(text))
        {
            await _repo.SetPayloadAsync(user, product.ID, null);
            lock (_signatureLock)
            {
                _signatures.Remove(user);
            }

            return (SignatureResult.Cleared, string.Empty);
        }

        var check = CreditSignatureFilter.Validate(text, _cfg.GetCVar(SoyuzCreditsCCVars.SignatureMaxLength),
            _cfg.GetCVar(SoyuzCreditsCCVars.SignatureBannedWords), out var clean);

        if (check != SignatureCheck.Ok)
            return (ToResult(check), string.Empty);

        if (await _repo.SetPayloadAsync(user, product.ID, clean) != EquipDbResult.Ok)
            return (SignatureResult.NotOwned, string.Empty);

        lock (_signatureLock)
        {
            _signatures[user] = (session.Name, clean, owned[product.ID].ExpiresAt);
        }

        Log.Info($"Подпись в конце раунда: {session.Name} ({user}): {clean}");
        return (SignatureResult.Ok, clean);
    }

    public async Task<bool> ClearSignatureAsync(Guid user)
    {
        var any = false;
        foreach (var product in _proto.EnumeratePrototypes<CreditProductPrototype>()
                     .Where(p => p.ProductType == CreditProductType.Signature))
        {
            if (await _repo.SetPayloadAsync(user, product.ID, null) == EquipDbResult.Ok)
                any = true;
        }

        lock (_signatureLock)
        {
            any |= _signatures.Remove(user);
        }

        return any;
    }

    private static SignatureResult ToResult(SignatureCheck check) => check switch
    {
        SignatureCheck.Empty => SignatureResult.Empty,
        SignatureCheck.TooLong => SignatureResult.TooLong,
        SignatureCheck.BadChars => SignatureResult.BadChars,
        SignatureCheck.Link => SignatureResult.Link,
        SignatureCheck.Banned => SignatureResult.Banned,
        _ => SignatureResult.Spam,
    };

    private void OnPlayerStatus(object? sender, SessionStatusEventArgs e)
    {
        if (e.NewStatus == SessionStatus.Connected)
            LoadSignature(e.Session);
    }

    private async void LoadSignature(ICommonSession session)
    {
        try
        {
            var user = session.UserId.UserId;
            foreach (var product in _proto.EnumeratePrototypes<CreditProductPrototype>()
                         .Where(p => p.ProductType == CreditProductType.Signature))
            {
                var data = await _repo.GetPayloadAsync(user, product.ID);
                if (data?.Payload is not { Length: > 0 } payload)
                    continue;

                lock (_signatureLock)
                {
                    _signatures[user] = (session.Name, payload, data.ExpiresAt);
                }

                return;
            }
        }
        catch (Exception e)
        {
            Log.Error($"Загрузка подписи игрока: {e}");
        }
    }

    private void OnRoundEndText(RoundEndTextAppendEvent ev)
    {
        List<(string Name, string Text)> lines;
        var now = DateTime.UtcNow;

        lock (_signatureLock)
        {
            lines = _signatures.Values
                .Where(s => s.Expires == null || s.Expires > now)
                .Select(s => (s.Name, s.Text))
                .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .Take(MaxRoundEndSignatures)
                .ToList();
        }

        if (lines.Count == 0 || _cfg.GetCVar(SoyuzCreditsCCVars.Frozen))
            return;

        ev.AddLine(Loc.GetString("credits-roundend-signatures"));
        foreach (var (name, text) in lines)
        {
            ev.AddLine(Loc.GetString("credits-roundend-signature-line",
                ("text", FormattedMessage.EscapeText(text)), ("name", FormattedMessage.EscapeText(name))));
        }
    }

    private void OnRoundRestart()
    {
        lock (_signatureLock)
        {
            var online = _players.Sessions.Select(s => s.UserId.UserId).ToHashSet();
            foreach (var user in _signatures.Keys.Where(u => !online.Contains(u)).ToList())
                _signatures.Remove(user);
        }

        foreach (var user in _nextUse.Keys.ToList())
            _nextUse.Remove(user);
    }
}

public enum SignatureResult { Ok, Cleared, NotOwned, Empty, TooLong, BadChars, Link, Banned, Spam, Frozen }
