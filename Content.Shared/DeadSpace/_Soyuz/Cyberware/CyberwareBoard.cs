// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Robust.Shared.Maths;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

/// <summary>Правила платы, общие для клиента (предпросмотр) и сервера (проверка).</summary>
public static class SoyuzCyberwareBoard
{
    private static readonly Vector2i[] SoyuzNeighbours = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    public static Vector2i SoyuzSource(int height) => new(0, height / 2);

    public static float SoyuzStrength(SoyuzCyberwareQuality quality) => quality switch
    {
        SoyuzCyberwareQuality.Crude => 0.6f,
        SoyuzCyberwareQuality.Factory => 0.8f,
        SoyuzCyberwareQuality.Gost => 1f,
        SoyuzCyberwareQuality.Mark => 1.15f,
        _ => 0f
    };

    public static List<Vector2i> SoyuzCells(SoyuzCyberwareChipComponent chip, Vector2i position, int rotation)
    {
        var cells = new List<Vector2i>();
        var min = new Vector2i(int.MaxValue, int.MaxValue);

        foreach (var cell in chip.Cells)
        {
            var rotated = cell;

            for (var i = 0; i < (rotation & 3); i++)
            {
                rotated = new Vector2i(-rotated.Y, rotated.X);
            }

            cells.Add(rotated);
            min = new Vector2i(Math.Min(min.X, rotated.X), Math.Min(min.Y, rotated.Y));
        }

        for (var i = 0; i < cells.Count; i++)
        {
            cells[i] = cells[i] - min + position;
        }

        return cells;
    }

    private static bool SoyuzTouches(List<Vector2i> first, List<Vector2i> second)
    {
        foreach (var cell in first)
        {
            foreach (var offset in SoyuzNeighbours)
            {
                if (second.Contains(cell + offset))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Возвращает false, если чипы выходят за плату, накладываются или ядер больше одного.</summary>
    public static bool SoyuzEvaluate(
        int width,
        int height,
        int target,
        ICollection<Vector2i> burnt,
        IReadOnlyList<(SoyuzCyberwareChipComponent Chip, Vector2i Position, int Rotation)> placed,
        out SoyuzCyberwareQuality quality,
        out bool[] powered,
        out bool[] hot)
    {
        quality = SoyuzCyberwareQuality.None;
        powered = new bool[placed.Count];
        hot = new bool[placed.Count];
        var shapes = new List<Vector2i>[placed.Count];
        var used = new HashSet<Vector2i>();
        var cores = 0;

        for (var i = 0; i < placed.Count; i++)
        {
            shapes[i] = SoyuzCells(placed[i].Chip, placed[i].Position, placed[i].Rotation);

            foreach (var cell in shapes[i])
            {
                if (cell.X < 0 || cell.Y < 0 || cell.X >= width || cell.Y >= height || burnt.Contains(cell) || !used.Add(cell))
                    return false;
            }

            if (placed[i].Chip.Kind == SoyuzCyberwareChipKind.Core && ++cores > 1)
                return false;
        }

        var source = SoyuzSource(height);
        var queue = new Queue<int>();

        for (var i = 0; i < placed.Count; i++)
        {
            if (placed[i].Chip.Kind == SoyuzCyberwareChipKind.Radiator || !shapes[i].Contains(source))
                continue;

            powered[i] = true;
            queue.Enqueue(i);
        }

        while (queue.TryDequeue(out var current))
        {
            if (placed[current].Chip.Kind != SoyuzCyberwareChipKind.Conductor)
                continue;

            for (var i = 0; i < placed.Count; i++)
            {
                if (powered[i] || placed[i].Chip.Kind == SoyuzCyberwareChipKind.Radiator || !SoyuzTouches(shapes[current], shapes[i]))
                    continue;

                powered[i] = true;
                queue.Enqueue(i);
            }
        }

        var coreOk = false;
        var working = 0;
        var overheated = 0;
        var reference = false;

        for (var i = 0; i < placed.Count; i++)
        {
            if (!powered[i])
                continue;

            if (placed[i].Chip.Kind == SoyuzCyberwareChipKind.Core)
                coreOk = true;

            if (placed[i].Chip.Kind != SoyuzCyberwareChipKind.Amplifier)
                continue;

            var cooled = false;

            for (var j = 0; j < placed.Count && !cooled; j++)
            {
                cooled = placed[j].Chip.Kind == SoyuzCyberwareChipKind.Radiator && SoyuzTouches(shapes[i], shapes[j]);
            }

            if (!cooled)
            {
                hot[i] = true;
                overheated++;
                continue;
            }

            working++;
            reference |= placed[i].Chip.Reference;
        }

        if (!coreOk)
            return true;

        if (working == 0)
            quality = SoyuzCyberwareQuality.Crude;
        else if (working < target)
            quality = SoyuzCyberwareQuality.Factory;
        else if (reference && overheated == 0)
            quality = SoyuzCyberwareQuality.Mark;
        else
            quality = SoyuzCyberwareQuality.Gost;

        return true;
    }
}
