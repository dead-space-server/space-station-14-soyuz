// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

/// <summary>Имена параметров, которые система протезирования читает сама. Любые другие имена доступны другим системам через <see cref="SoyuzCyberwareParametersChangedEvent"/>.</summary>
public static class SoyuzCyberwareParameters
{
    public const string WalkSpeed = "WalkSpeed";
    public const string SprintSpeed = "SprintSpeed";
    public const string MetabolismInterval = "MetabolismInterval";
    public const string HumanityMax = "HumanityMax";
    public const string CritThresholdBonus = "CritThresholdBonus";
    public const string DeadThresholdBonus = "DeadThresholdBonus";
    public const string BleedReduction = "BleedReduction";
    public const string MaxReagentsProcessable = "MaxReagentsProcessable";
    public const string SilentSteps = "SilentSteps";
    public const string AttackRate = "AttackRate";
    public const string HumanityResist = "HumanityResist";
    public const string RespiratorSaturation = "RespiratorSaturation";
    public const string HeatThresholdBonus = "HeatThresholdBonus";
    public const string ColdThresholdBonus = "ColdThresholdBonus";
    public const string BloodRefresh = "BloodRefresh";
    public const string BloodlossThresholdShift = "BloodlossThresholdShift";
}

/// <summary>Суммарные параметры всех установленных имплантов тела: (база + сложение) * умножение.</summary>
public sealed class SoyuzCyberwareAggregate
{
    public readonly Dictionary<string, float> Added = new();
    public readonly Dictionary<string, float> Multiplied = new();

    /// <summary>Качество импланта, вклад которого сейчас добавляется.</summary>
    public float Strength = 1f;

    public void Clear()
    {
        Added.Clear();
        Multiplied.Clear();
        Strength = 1f;
    }

    public void Add(string name, float value)
    {
        value *= Strength;
        Added[name] = Added.TryGetValue(name, out var current) ? current + value : value;
    }

    public void Multiply(string name, float value)
    {
        value = 1f + (value - 1f) * Strength;
        Multiplied[name] = Multiplied.TryGetValue(name, out var current) ? current * value : value;
    }

    public float Get(string name, float baseValue)
    {
        var added = Added.TryGetValue(name, out var a) ? a : 0f;
        var multiplied = Multiplied.TryGetValue(name, out var m) ? m : 1f;
        return (baseValue + added) * multiplied;
    }
}

/// <summary>Вызывается на теле после каждого пересчёта имплантов. Подписывайтесь, чтобы применять свои параметры.</summary>
[ByRefEvent]
public readonly record struct SoyuzCyberwareParametersChangedEvent(EntityUid Body, SoyuzCyberwareAggregate Aggregate);

/// <summary>Эффект импланта. Новый эффект: наследник с нужными полями и переопределением Collect, Apply или Remove.</summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class SoyuzCyberwareEffect
{
    /// <summary>Свой текст для окна капсулы (ключ локализации или обычный текст). Если задан, автоматическое описание не показывается.</summary>
    [DataField]
    public string? Description;

    public void AppendDescription(List<string> lines)
    {
        if (!string.IsNullOrEmpty(Description))
            lines.Add(Resolve(Description));
        else
            Describe(lines);
    }

    protected virtual void Describe(List<string> lines)
    {
    }

    protected static string Resolve(string text)
    {
        var loc = IoCManager.Resolve<ILocalizationManager>();
        return loc.TryGetString(text, out var localized) ? localized : text;
    }

    protected static string Percent(float ratio)
    {
        var delta = MathF.Round((ratio - 1f) * 100f);
        return $"{delta:+0;-0;0}%";
    }

    /// <summary>Добавляет вклад в суммарные параметры. Вызывается при каждом пересчёте.</summary>
    public virtual void Collect(SoyuzCyberwareAggregate aggregate)
    {
    }

    /// <summary>Один раз при установке.</summary>
    public virtual void Apply(EntityUid body, IEntityManager entMan)
    {
    }

    /// <summary>Один раз при извлечении.</summary>
    public virtual void Remove(EntityUid body, IEntityManager entMan)
    {
    }
}

public enum SoyuzCyberwareParameterMode : byte
{
    Add,
    Multiply
}

/// <summary>Произвольный именованный параметр.</summary>
public sealed partial class SoyuzCyberwareParameterEffect : SoyuzCyberwareEffect
{
    [DataField(required: true)]
    public string Name = string.Empty;

    [DataField]
    public float Value = 1f;

    [DataField]
    public SoyuzCyberwareParameterMode Mode = SoyuzCyberwareParameterMode.Multiply;

    public override void Collect(SoyuzCyberwareAggregate aggregate)
    {
        if (Mode == SoyuzCyberwareParameterMode.Add)
            aggregate.Add(Name, Value);
        else
            aggregate.Multiply(Name, Value);
    }

    protected override void Describe(List<string> lines)
    {
        var name = Resolve("cyberware-param-" + Name);
        var value = Mode == SoyuzCyberwareParameterMode.Add ? $"{Value:+0.##;-0.##;0}" : Percent(Value);
        lines.Add(Loc.GetString("cyberware-effect-parameter", ("name", name), ("value", value)));
    }
}

public sealed partial class SoyuzCyberwareSpeedEffect : SoyuzCyberwareEffect
{
    [DataField]
    public float Walk = 1f;

    [DataField]
    public float Sprint = 1f;

    public override void Collect(SoyuzCyberwareAggregate aggregate)
    {
        aggregate.Multiply(SoyuzCyberwareParameters.WalkSpeed, Walk);
        aggregate.Multiply(SoyuzCyberwareParameters.SprintSpeed, Sprint);
    }

    protected override void Describe(List<string> lines)
    {
        if (Walk != 1f)
            lines.Add(Loc.GetString("cyberware-effect-walk", ("value", Percent(Walk))));

        if (Sprint != 1f)
            lines.Add(Loc.GetString("cyberware-effect-sprint", ("value", Percent(Sprint))));
    }
}

/// <summary>Множитель интервала метаболизма: меньше 1 — метаболизм быстрее.</summary>
public sealed partial class SoyuzCyberwareMetabolismEffect : SoyuzCyberwareEffect
{
    [DataField]
    public float IntervalMultiplier = 1f;

    public override void Collect(SoyuzCyberwareAggregate aggregate)
    {
        aggregate.Multiply(SoyuzCyberwareParameters.MetabolismInterval, IntervalMultiplier);
    }

    protected override void Describe(List<string> lines)
    {
        if (IntervalMultiplier > 0f)
            lines.Add(Loc.GetString("cyberware-effect-metabolism", ("value", Percent(1f / IntervalMultiplier))));
    }
}

/// <summary>Добавляет сумму к максимуму человечности.</summary>
public sealed partial class SoyuzCyberwareHumanityMaxEffect : SoyuzCyberwareEffect
{
    [DataField]
    public float Bonus;

    public override void Collect(SoyuzCyberwareAggregate aggregate)
    {
        aggregate.Add(SoyuzCyberwareParameters.HumanityMax, Bonus);
    }

    protected override void Describe(List<string> lines)
    {
        lines.Add(Loc.GetString("cyberware-effect-humanity-max", ("value", $"{Bonus:+0.##;-0.##;0}")));
    }
}

/// <summary>Добавляет телу компоненты, пока имплант установлен.</summary>
public sealed partial class SoyuzCyberwareAddComponentsEffect : SoyuzCyberwareEffect
{
    [DataField(required: true)]
    public ComponentRegistry Components = new();

    public override void Apply(EntityUid body, IEntityManager entMan)
    {
        entMan.AddComponents(body, Components, false);
    }

    public override void Remove(EntityUid body, IEntityManager entMan)
    {
        entMan.RemoveComponents(body, Components);
    }

    protected override void Describe(List<string> lines)
    {
        var list = string.Empty;

        foreach (var name in Components.Keys)
        {
            list = list == string.Empty ? name : $"{list}, {name}";
        }

        lines.Add(Loc.GetString("cyberware-effect-components", ("list", list)));
    }
}
