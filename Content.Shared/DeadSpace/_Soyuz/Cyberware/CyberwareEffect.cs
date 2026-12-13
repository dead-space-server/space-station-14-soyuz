// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System.Collections.Generic;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Shared.DeadSpace._Soyuz.Cyberware;

/// <summary>Имена параметров, которые система протезирования читает сама. Любые другие имена доступны другим системам через <see cref="CyberwareParametersChangedEvent"/>.</summary>
public static class CyberwareParameters
{
    public const string WalkSpeed = "WalkSpeed";
    public const string SprintSpeed = "SprintSpeed";
    public const string MetabolismInterval = "MetabolismInterval";
    public const string HumanityMax = "HumanityMax";
}

/// <summary>Суммарные параметры всех установленных имплантов тела: (база + сложение) * умножение.</summary>
public sealed class CyberwareAggregate
{
    public readonly Dictionary<string, float> Added = new();
    public readonly Dictionary<string, float> Multiplied = new();

    public void Clear()
    {
        Added.Clear();
        Multiplied.Clear();
    }

    public void Add(string name, float value)
    {
        Added[name] = Added.TryGetValue(name, out var current) ? current + value : value;
    }

    public void Multiply(string name, float value)
    {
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
public readonly record struct CyberwareParametersChangedEvent(EntityUid Body, CyberwareAggregate Aggregate);

/// <summary>Эффект импланта. Новый эффект: наследник с нужными полями и переопределением Collect, Apply или Remove.</summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class CyberwareEffect
{
    /// <summary>Добавляет вклад в суммарные параметры. Вызывается при каждом пересчёте.</summary>
    public virtual void Collect(CyberwareAggregate aggregate)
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

public enum CyberwareParameterMode : byte
{
    Add,
    Multiply
}

/// <summary>Произвольный именованный параметр.</summary>
public sealed partial class CyberwareParameterEffect : CyberwareEffect
{
    [DataField(required: true)]
    public string Name = string.Empty;

    [DataField]
    public float Value = 1f;

    [DataField]
    public CyberwareParameterMode Mode = CyberwareParameterMode.Multiply;

    public override void Collect(CyberwareAggregate aggregate)
    {
        if (Mode == CyberwareParameterMode.Add)
            aggregate.Add(Name, Value);
        else
            aggregate.Multiply(Name, Value);
    }
}

public sealed partial class CyberwareSpeedEffect : CyberwareEffect
{
    [DataField]
    public float Walk = 1f;

    [DataField]
    public float Sprint = 1f;

    public override void Collect(CyberwareAggregate aggregate)
    {
        aggregate.Multiply(CyberwareParameters.WalkSpeed, Walk);
        aggregate.Multiply(CyberwareParameters.SprintSpeed, Sprint);
    }
}

/// <summary>Множитель интервала метаболизма: меньше 1 — метаболизм быстрее.</summary>
public sealed partial class CyberwareMetabolismEffect : CyberwareEffect
{
    [DataField]
    public float IntervalMultiplier = 1f;

    public override void Collect(CyberwareAggregate aggregate)
    {
        aggregate.Multiply(CyberwareParameters.MetabolismInterval, IntervalMultiplier);
    }
}

/// <summary>Добавляет сумму к максимуму человечности.</summary>
public sealed partial class CyberwareHumanityMaxEffect : CyberwareEffect
{
    [DataField]
    public float Bonus;

    public override void Collect(CyberwareAggregate aggregate)
    {
        aggregate.Add(CyberwareParameters.HumanityMax, Bonus);
    }
}

/// <summary>Добавляет телу компоненты, пока имплант установлен.</summary>
public sealed partial class CyberwareAddComponentsEffect : CyberwareEffect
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
}
