// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using System.Collections.Generic;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared.DeadSpace._Soyuz.Marta;

/// <summary>
/// Когда состояние Марты включается само. Default — по умолчанию, Alert — по коду станции (alertLevels), Idle — долгое бездействие, Spam — спам кликов, RoundStart — скоро старт раунда, Farewell — Марта прощается перед выключением
/// </summary>
public enum MartaMoodSituation : byte
{
    Default,
    Alert,
    Idle,
    Spam,
    RoundStart,
    Farewell,
}

public enum MartaTrigger : byte
{
    Greeting,
    Click,
    Idle,
    Spam,
    Wake,
    RoundStart,
    Alert,
    Farewell,
}

/// <summary>
/// Состояние Марты в лобби: портрет, подпись, цвет и ситуация, в которой оно включается
/// </summary>
[Prototype]
public sealed partial class MartaMoodPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public string Label = string.Empty;

    /// <summary>
    /// Путь к картинке строкой, чтобы YAML linter не требовал файл
    /// </summary>
    [DataField]
    public string Portrait = string.Empty;

    [DataField]
    public MartaMoodSituation Situation = MartaMoodSituation.Default;

    [DataField]
    public List<string> AlertLevels = new();

    [DataField]
    public Color Color = Color.FromHex("#a888ff");
}

/// <summary>
/// Фраза Марты
/// </summary>
[Prototype]
public sealed partial class MartaPhrasePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public string Text = string.Empty;

    [DataField]
    public SoundSpecifier? Sound;

    [DataField]
    public List<MartaTrigger> Triggers = new() { MartaTrigger.Click };

    [DataField]
    public List<ProtoId<MartaMoodPrototype>> Moods = new();

    [DataField]
    public List<string> AlertLevels = new();

    [DataField]
    public float Weight = 1f;
}
