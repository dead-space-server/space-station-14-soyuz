// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Pure event selection logic, kept separate so it can be unit tested.
/// </summary>
public static class RedspaceEventSelector
{
    public static bool IsEligible(RedspaceEventPrototype proto, float level)
    {
        return proto.Weight > 0f && level >= proto.MinInstability && level <= proto.MaxInstability;
    }

    /// <summary>
    /// Events that fit the level and are not on cooldown.
    /// </summary>
    public static List<RedspaceEventPrototype> GetCandidates(
        IEnumerable<RedspaceEventPrototype> all,
        float level,
        TimeSpan now,
        IReadOnlyDictionary<RedspaceEventPrototype, TimeSpan> nextAllowed)
    {
        var result = new List<RedspaceEventPrototype>();

        foreach (var proto in all)
        {
            if (!IsEligible(proto, level))
                continue;

            if (nextAllowed.TryGetValue(proto, out var allowedAt) && now < allowedAt)
                continue;

            result.Add(proto);
        }

        return result;
    }

    /// <summary>
    /// Weighted pick. Roll is in [0, 1).
    /// </summary>
    public static RedspaceEventPrototype? PickWeighted(IReadOnlyList<RedspaceEventPrototype> candidates, float roll)
    {
        var total = 0f;
        foreach (var proto in candidates)
        {
            total += MathF.Max(0f, proto.Weight);
        }

        if (candidates.Count == 0 || total <= 0f)
            return null;

        var target = Math.Clamp(roll, 0f, 1f) * total;
        var cumulative = 0f;
        RedspaceEventPrototype? last = null;

        foreach (var proto in candidates)
        {
            if (proto.Weight <= 0f)
                continue;

            cumulative += proto.Weight;
            last = proto;

            if (target < cumulative)
                return proto;
        }

        return last;
    }
}
