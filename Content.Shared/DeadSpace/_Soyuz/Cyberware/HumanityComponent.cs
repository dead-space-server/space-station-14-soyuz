// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Serialization;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

/// <summary>Человечность: Max минус цена установленных имплантов минус безвозвратные потери.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SoyuzHumanityComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Max = 100f;

    /// <summary>Бонус к максимуму от имплантов.</summary>
    [ViewVariables, AutoNetworkedField]
    public float MaxBonus;

    [DataField, AutoNetworkedField]
    public float Current = 100f;

    [DataField, AutoNetworkedField]
    public float PermanentLoss;

    /// <summary>Выключена ли человечность у этого тела (задаётся профилем сущности или расы).</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Enabled = true;

    /// <summary>Индекс активной стадии из <see cref="Stages"/>, -1 если человечность в норме.</summary>
    [ViewVariables, AutoNetworkedField]
    public int StageIndex = -1;

    [DataField]
    public List<SoyuzHumanityStage> Stages = new()
    {
        new SoyuzHumanityStage
        {
            Below = 70f,
            WalkModifier = 0.95f,
            SprintModifier = 0.95f,
            JitterAmplitude = 2f,
            JitterFrequency = 4f,
            Message = "cyberware-stage-tremor"
        },
        new SoyuzHumanityStage
        {
            Below = 40f,
            WalkModifier = 0.85f,
            SprintModifier = 0.85f,
            JitterAmplitude = 5f,
            JitterFrequency = 6f,
            Message = "cyberware-stage-glitch"
        },
        new SoyuzHumanityStage
        {
            Below = 15f,
            WalkModifier = 0.7f,
            SprintModifier = 0.7f,
            JitterAmplitude = 9f,
            JitterFrequency = 9f,
            Message = "cyberware-stage-prepsychosis"
        }
    };

    [ViewVariables]
    public TimeSpan NextEffectTime;
}

/// <summary>Стадия деградации: действует, пока человечность ниже <see cref="Below"/>. Сообщение — ключ локализации или текст.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class SoyuzHumanityStage
{
    [DataField(required: true)]
    public float Below;

    [DataField]
    public float WalkModifier = 1f;

    [DataField]
    public float SprintModifier = 1f;

    [DataField]
    public float JitterAmplitude;

    [DataField]
    public float JitterFrequency = 4f;

    [DataField]
    public string Message = string.Empty;
}
