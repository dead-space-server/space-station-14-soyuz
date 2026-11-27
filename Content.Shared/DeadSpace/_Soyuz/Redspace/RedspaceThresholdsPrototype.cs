// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Presentation data of a single <see cref="RedspaceState"/>.
/// Name and Description accept either a localization key or plain text.
/// </summary>
[DataDefinition]
public sealed partial class RedspaceStateInfo
{
    [DataField]
    public string Name = string.Empty;

    [DataField]
    public string Description = string.Empty;

    [DataField]
    public Color Color = Color.White;

    [DataField]
    public bool Blink;
}

/// <summary>
/// Thresholds of the redspace scale (0-100) and presentation of each state.
/// </summary>
[Prototype]
public sealed partial class RedspaceThresholdsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public float UnstableFrom = 30f;

    [DataField]
    public float CriticalFrom = 60f;

    [DataField]
    public float BreachFrom = 85f;

    [DataField]
    public float Hysteresis;

    [DataField]
    public Dictionary<RedspaceState, RedspaceStateInfo> States = new();

    /// <summary>
    /// Pure state lookup without hysteresis.
    /// </summary>
    public RedspaceState GetState(float level)
    {
        if (level >= BreachFrom)
            return RedspaceState.Breach;
        if (level >= CriticalFrom)
            return RedspaceState.Critical;
        if (level >= UnstableFrom)
            return RedspaceState.Unstable;
        return RedspaceState.Stable;
    }

    /// <summary>
    /// State lookup with hysteresis applied to downward transitions.
    /// </summary>
    public RedspaceState GetState(float level, RedspaceState current)
    {
        var raw = GetState(level);
        if (raw >= current)
            return raw;

        var candidate = GetState(level + Hysteresis);
        return candidate < current ? candidate : current;
    }

    public RedspaceStateInfo GetInfo(RedspaceState state)
    {
        return States.TryGetValue(state, out var info) ? info : new RedspaceStateInfo();
    }
}
