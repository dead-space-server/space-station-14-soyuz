// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

namespace Content.Server.DeadSpace._Soyuz.Cyberware;

/// <summary>Киберпсихоз: тело управляется ИИ и охотится на ближайших живых существ, сначала на тех, кем управляют игроки.</summary>
[RegisterComponent]
public sealed partial class SoyuzCyberpsychosisComponent : Component
{
    [DataField]
    public float SearchRange = 14f;

    [DataField]
    public float SpeedModifier = 1.15f;

    [ViewVariables]
    public bool Active;

    [ViewVariables]
    public EntityUid? MindId;

    [ViewVariables]
    public TimeSpan NextRetarget;
}
