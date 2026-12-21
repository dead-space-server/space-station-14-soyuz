// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.IoC;
using Robust.Shared.Utility;

namespace Content.Client.DeadSpace._Soyuz.Cyberware;

/// <summary>Перенос текста по словам и мелкий шрифт для ячеек и кнопок окна протезирования.</summary>
public static class SoyuzCyberwareText
{
    private static readonly Dictionary<int, Font> Fonts = new();

    /// <summary>Размер шрифта под масштаб окна.</summary>
    public static int SoyuzFontSize(float baseSize, float scale)
    {
        return Math.Clamp((int) MathF.Round(baseSize * scale), 7, 28);
    }

    /// <summary>Шрифт нужного размера. Null, если файл шрифта не найден: тогда остаётся шрифт по умолчанию.</summary>
    public static Font? SoyuzFont(int size)
    {
        if (Fonts.TryGetValue(size, out var cached))
            return cached;

        var cache = IoCManager.Resolve<IResourceCache>();

        if (!cache.TryGetResource<FontResource>(new ResPath("/Fonts/NotoSans/NotoSans-Regular.ttf"), out var resource))
            return null;

        var font = new VectorFont(resource, size);
        Fonts[size] = font;
        return font;
    }

    /// <summary>Разбивает текст на строки не длиннее perLine, не больше maxLines строк; лишнее заменяется многоточием.</summary>
    public static string SoyuzWrap(string text, int perLine, int maxLines)
    {
        var lines = new List<string>();
        var current = string.Empty;

        foreach (var raw in SoyuzWords(text))
        {
            var word = raw;

            while (word.Length > perLine)
            {
                if (current.Length > 0)
                {
                    lines.Add(current);
                    current = string.Empty;
                }

                lines.Add(word.Substring(0, perLine - 1) + "-");
                word = word.Substring(perLine - 1);
            }

            if (current.Length == 0)
                current = word;
            else if (current.Length + 1 + word.Length <= perLine)
                current = current + " " + word;
            else
            {
                lines.Add(current);
                current = word;
            }
        }

        if (current.Length > 0)
            lines.Add(current);

        if (lines.Count > maxLines)
        {
            while (lines.Count > maxLines)
            {
                lines.RemoveAt(lines.Count - 1);
            }

            var last = lines[maxLines - 1];
            lines[maxLines - 1] = last.Length >= perLine ? last.Substring(0, perLine - 1) + "…" : last + "…";
        }

        var result = string.Empty;

        for (var i = 0; i < lines.Count; i++)
        {
            result = i == 0 ? lines[i] : result + "\n" + lines[i];
        }

        return result;
    }

    private static List<string> SoyuzWords(string text)
    {
        var words = new List<string>();
        var start = -1;

        for (var i = 0; i <= text.Length; i++)
        {
            var separator = i == text.Length || text[i] == ' ' || text[i] == '\n';

            if (!separator)
            {
                if (start < 0)
                    start = i;

                continue;
            }

            if (start >= 0)
            {
                words.Add(text.Substring(start, i - start));
                start = -1;
            }
        }

        return words;
    }
}
