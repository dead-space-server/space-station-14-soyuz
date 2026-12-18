// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Audio;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Announcement texts for transitions into one state. Texts accept a localization key or plain text
/// and may use $level and $state.
/// </summary>
[DataDefinition]
public sealed partial class RedspaceAnnouncementEntry
{
    [DataField]
    public string Rising = string.Empty;

    [DataField]
    public string Falling = string.Empty;

    [DataField]
    public bool PlaySound = true;

    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>
    /// Text for the transition direction, or null when it is not set.
    /// </summary>
    public string? GetMessage(bool rising)
    {
        var text = rising ? Rising : Falling;
        return string.IsNullOrEmpty(text) ? null : text;
    }
}

/// <summary>
/// Station announcements on state changes of the scale it sits on.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceAnnouncementComponent : Component
{
    [DataField]
    public bool Enabled = true;

    [DataField]
    public string Sender = "redspace-announcement-sender";

    [DataField]
    public Dictionary<RedspaceState, RedspaceAnnouncementEntry> States = new();

    [DataField]
    public TimeSpan FallingCooldown = TimeSpan.FromSeconds(60);

    public TimeSpan NextFalling;
}
