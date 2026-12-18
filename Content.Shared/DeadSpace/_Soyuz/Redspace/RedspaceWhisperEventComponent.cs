// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Robust.Shared.Maths;

namespace Content.Shared.DeadSpace._Soyuz.Redspace;

/// <summary>
/// Game rule: a few living crew members hear a whisper in their chat.
/// </summary>
[RegisterComponent]
public sealed partial class RedspaceWhisperEventComponent : Component
{
    [DataField]
    public List<string> Messages = new();

    [DataField]
    public int MinTargets = 1;

    [DataField]
    public int MaxTargets = 3;

    [DataField]
    public Color Color = Color.FromHex("#B388FF");

    public bool Triggered;
}
