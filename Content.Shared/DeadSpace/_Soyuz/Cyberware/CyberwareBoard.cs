// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Robust.Shared.Maths;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

public readonly record struct SoyuzCyberwareBoardSpec(
    int Width,
    int Height,
    int Target,
    int Power,
    ICollection<Vector2i> Burnt,
    ICollection<Vector2i> Gold,
    ICollection<Vector2i> HotCells);

public readonly record struct SoyuzCyberwarePlaced(SoyuzCyberwareChipComponent Chip, Vector2i Position, int Rotation);

public sealed class SoyuzCyberwareBoardResult
{
    public SoyuzCyberwareQuality Quality;
    public int PowerUsed;
    public int Working;
    public bool Overloaded;
    public bool[] Powered = Array.Empty<bool>();
    public bool[] Hot = Array.Empty<bool>();
    public bool[] Jammed = Array.Empty<bool>();
    public HashSet<SoyuzCyberwareModule> Modules = new();
}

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

    private static Vector2i SoyuzRotate(Vector2i cell, int rotation)
    {
        for (var i = 0; i < (rotation & 3); i++)
        {
            cell = new Vector2i(-cell.Y, cell.X);
        }

        return cell;
    }

    /// <summary>Клетки и выводы чипа в координатах платы. Пустой список выводов означает контакт с любой стороны.</summary>
    public static (List<Vector2i> Cells, List<Vector2i> Pins) SoyuzShape(SoyuzCyberwareChipComponent chip, Vector2i position, int rotation)
    {
        var cells = new List<Vector2i>();
        var pins = new List<Vector2i>();
        var min = new Vector2i(int.MaxValue, int.MaxValue);

        foreach (var cell in chip.Cells)
        {
            var rotated = SoyuzRotate(cell, rotation);
            cells.Add(rotated);
            min = new Vector2i(Math.Min(min.X, rotated.X), Math.Min(min.Y, rotated.Y));
        }

        for (var i = 0; i < cells.Count; i++)
        {
            cells[i] = cells[i] - min + position;
        }

        foreach (var pin in chip.Pins)
        {
            pins.Add(SoyuzRotate(pin, rotation) - min + position);
        }

        return (cells, pins);
    }

    private static bool SoyuzAdjacent(Vector2i first, Vector2i second)
    {
        return Math.Abs(first.X - second.X) + Math.Abs(first.Y - second.Y) == 1;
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

    /// <summary>Выводы обоих чипов должны смотреть друг на друга.</summary>
    private static bool SoyuzConnected((List<Vector2i> Cells, List<Vector2i> Pins) first, (List<Vector2i> Cells, List<Vector2i> Pins) second)
    {
        foreach (var a in first.Cells)
        {
            foreach (var b in second.Cells)
            {
                if (SoyuzAdjacent(a, b)
                    && (first.Pins.Count == 0 || first.Pins.Contains(b))
                    && (second.Pins.Count == 0 || second.Pins.Contains(a)))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Возвращает false, если расстановка невозможна: выход за плату, наложение, повтор ядра или модуля.</summary>
    public static bool SoyuzEvaluate(SoyuzCyberwareBoardSpec board, IReadOnlyList<SoyuzCyberwarePlaced> placed, out SoyuzCyberwareBoardResult result)
    {
        var count = placed.Count;
        result = new SoyuzCyberwareBoardResult
        {
            Powered = new bool[count],
            Hot = new bool[count],
            Jammed = new bool[count]
        };

        var shapes = new (List<Vector2i> Cells, List<Vector2i> Pins)[count];
        var used = new HashSet<Vector2i>();
        var modules = new HashSet<SoyuzCyberwareModule>();
        var cores = 0;

        for (var i = 0; i < count; i++)
        {
            var chip = placed[i].Chip;
            shapes[i] = SoyuzShape(chip, placed[i].Position, placed[i].Rotation);

            foreach (var cell in shapes[i].Cells)
            {
                if (cell.X < 0 || cell.Y < 0 || cell.X >= board.Width || cell.Y >= board.Height || board.Burnt.Contains(cell) || !used.Add(cell))
                    return false;
            }

            if (chip.Kind == SoyuzCyberwareChipKind.Core && ++cores > 1)
                return false;

            if (chip.Kind == SoyuzCyberwareChipKind.Module && !modules.Add(chip.Module))
                return false;

            result.PowerUsed += chip.Power;
        }

        result.Overloaded = result.PowerUsed > board.Power;

        var source = SoyuzSource(board.Height);
        var queue = new Queue<int>();

        for (var i = 0; i < count; i++)
        {
            if (placed[i].Chip.Kind == SoyuzCyberwareChipKind.Radiator
                || !shapes[i].Cells.Contains(source)
                || shapes[i].Pins.Count > 0 && !shapes[i].Pins.Contains(source - new Vector2i(1, 0)))
                continue;

            result.Powered[i] = true;
            queue.Enqueue(i);
        }

        while (queue.TryDequeue(out var current))
        {
            if (placed[current].Chip.Kind != SoyuzCyberwareChipKind.Conductor)
                continue;

            for (var i = 0; i < count; i++)
            {
                if (result.Powered[i] || placed[i].Chip.Kind == SoyuzCyberwareChipKind.Radiator || !SoyuzConnected(shapes[current], shapes[i]))
                    continue;

                result.Powered[i] = true;
                queue.Enqueue(i);
            }
        }

        var coreOk = false;
        var reference = false;
        var spoiled = false;

        for (var i = 0; i < count; i++)
        {
            if (!result.Powered[i])
                continue;

            var chip = placed[i].Chip;

            if (chip.Kind == SoyuzCyberwareChipKind.Core)
                coreOk = true;

            if (chip.Kind == SoyuzCyberwareChipKind.Module)
                result.Modules.Add(chip.Module);

            if (chip.Kind != SoyuzCyberwareChipKind.Amplifier)
                continue;

            var radiators = 0;

            for (var j = 0; j < count; j++)
            {
                if (j == i || !SoyuzTouches(shapes[i].Cells, shapes[j].Cells))
                    continue;

                var other = placed[j].Chip.Kind;

                if (other == SoyuzCyberwareChipKind.Radiator)
                    radiators++;
                else if (other is SoyuzCyberwareChipKind.Amplifier or SoyuzCyberwareChipKind.Core)
                    result.Jammed[i] = true;
            }

            var needed = shapes[i].Cells.Exists(board.HotCells.Contains) ? 2 : 1;
            result.Hot[i] = radiators < needed;

            if (result.Jammed[i] || result.Hot[i])
            {
                spoiled = true;
                continue;
            }

            result.Working += shapes[i].Cells.Exists(board.Gold.Contains) ? 2 : 1;
            reference |= chip.Reference;
        }

        if (!coreOk)
        {
            result.Modules.Clear();
            return true;
        }

        if (result.Working == 0)
            result.Quality = SoyuzCyberwareQuality.Crude;
        else if (result.Working < board.Target)
            result.Quality = SoyuzCyberwareQuality.Factory;
        else if (reference && !spoiled)
            result.Quality = SoyuzCyberwareQuality.Mark;
        else
            result.Quality = SoyuzCyberwareQuality.Gost;

        return true;
    }
}
