// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Localization;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Prototype strings may hold either a localization key or plain text.
/// This helper resolves both cases.
/// </summary>
public static class RedspaceLoc
{
    public static string Resolve(ILocalizationManager loc, string textOrKey, params (string, object)[] args)
    {
        if (string.IsNullOrEmpty(textOrKey))
            return string.Empty;

        return loc.TryGetString(textOrKey, out var result, args) ? result : textOrKey;
    }
}
