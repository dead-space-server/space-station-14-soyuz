// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

[Serializable, NetSerializable]
public enum RedspaceMarkerKind : byte
{
    Event,
    Threshold,
    Admin,
    AbilityGained,
    AbilityLost,
    Demon,
    Other,
    Core,
}

/// <summary>
/// Event marker shown on the chart. Text and Detail accept a localization key or plain text;
/// Detail is passed to the text as the $detail argument.
/// </summary>
[Serializable, NetSerializable]
public sealed class RedspaceHistoryTag
{
    public readonly RedspaceMarkerKind Kind;
    public readonly string Text;
    public readonly string? Detail;

    public RedspaceHistoryTag(RedspaceMarkerKind kind, string text, string? detail = null)
    {
        Kind = kind;
        Text = text;
        Detail = detail;
    }
}

/// <summary>
/// One history sample: time, level and markers that happened at that moment.
/// </summary>
[Serializable, NetSerializable]
public sealed class RedspaceHistoryPoint
{
    public readonly TimeSpan Time;
    public readonly float Level;
    public readonly List<RedspaceHistoryTag> Tags;

    public RedspaceHistoryPoint(TimeSpan time, float level)
        : this(time, level, new List<RedspaceHistoryTag>())
    {
    }

    public RedspaceHistoryPoint(TimeSpan time, float level, List<RedspaceHistoryTag> tags)
    {
        Time = time;
        Level = level;
        Tags = tags;
    }
}
