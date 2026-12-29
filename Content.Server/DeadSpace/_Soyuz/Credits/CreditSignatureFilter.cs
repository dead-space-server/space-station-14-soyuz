// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Content.Server.DeadSpace._Soyuz.Credits;

public enum SignatureCheck { Ok, Empty, TooLong, BadChars, Link, Banned, Spam }

public static class CreditSignatureFilter
{
    private static readonly Regex Link = new(
        @"(https?:|www\.|discord\.(gg|com)|t\.me|\b[\p{L}\d-]+\.(com|ru|net|org|gg|io|me|su|рф|xyz|tv|info)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex Repeats = new(@"(.)\1{7,}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static SignatureCheck Validate(string? raw, int maxLength, string? bannedWords, out string clean)
    {
        clean = string.Empty;

        var text = string.Join(' ', (raw ?? string.Empty).Split((char[]?) null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length == 0)
            return SignatureCheck.Empty;

        if (text.Length > Math.Max(1, maxLength))
            return SignatureCheck.TooLong;

        foreach (var ch in text)
        {
            var category = char.GetUnicodeCategory(ch);
            if (char.IsControl(ch)
                || category is UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned
                    or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                return SignatureCheck.BadChars;
            }
        }

        if (Link.IsMatch(text))
            return SignatureCheck.Link;

        if (Repeats.IsMatch(text))
            return SignatureCheck.Spam;

        if (ContainsBanned(text, bannedWords))
            return SignatureCheck.Banned;

        clean = text;
        return SignatureCheck.Ok;
    }

    private static bool ContainsBanned(string text, string? bannedWords)
    {
        if (string.IsNullOrWhiteSpace(bannedWords))
            return false;

        var words = bannedWords
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Fold)
            .Where(w => w.Length > 0)
            .ToArray();

        if (words.Length == 0)
            return false;

        var plain = text.ToLowerInvariant().Replace('ё', 'е');
        var folded = Fold(text);

        return words.Any(w => plain.Contains(w, StringComparison.Ordinal) || folded.Contains(w, StringComparison.Ordinal));
    }

    private static string Fold(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
                sb.Append(ch == 'ё' ? 'е' : ch);
        }

        return sb.ToString();
    }
}
