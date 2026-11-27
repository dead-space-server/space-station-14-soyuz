// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Redspace;
using NUnit.Framework;

namespace Content.Tests.DeadSpace._Soyuz.Redspace;

[TestFixture]
[TestOf(typeof(RedspaceStabilizerMath))]
public sealed class RedspaceStabilizerTest
{
    private const float MaxInput = 40f;
    private const float Overload = 60f;
    private const float MinEfficiency = 0.1f;

    [TestCase(0f)]
    [TestCase(25f)]
    [TestCase(40f)]
    public void BelowMaxInput_IsFullEfficiency(float level)
    {
        Assert.That(RedspaceStabilizerMath.ComputeEfficiency(level, MaxInput, Overload, MinEfficiency), Is.EqualTo(1f));
    }

    [Test]
    public void Midway_IsLinearlyInterpolated()
    {
        var efficiency = RedspaceStabilizerMath.ComputeEfficiency(50f, MaxInput, Overload, MinEfficiency);
        Assert.That(efficiency, Is.EqualTo(0.55f).Within(1e-5f));
    }

    [TestCase(60f)]
    [TestCase(80f)]
    [TestCase(100f)]
    public void AtOrAboveOverload_IsMinEfficiency(float level)
    {
        var efficiency = RedspaceStabilizerMath.ComputeEfficiency(level, MaxInput, Overload, MinEfficiency);
        Assert.That(efficiency, Is.EqualTo(MinEfficiency).Within(1e-5f));
    }

    [Test]
    public void OverloadNotAboveMaxInput_DropsToMinimumImmediately()
    {
        var efficiency = RedspaceStabilizerMath.ComputeEfficiency(41f, 40f, 40f, MinEfficiency);
        Assert.That(efficiency, Is.EqualTo(MinEfficiency).Within(1e-5f));
    }
}
