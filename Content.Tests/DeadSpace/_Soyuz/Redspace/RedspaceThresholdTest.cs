// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Redspace;
using NUnit.Framework;

namespace Content.Tests.DeadSpace._Soyuz.Redspace;

[TestFixture]
[TestOf(typeof(RedspaceThresholdsPrototype))]
public sealed class RedspaceThresholdTest
{
    [TestCase(0f, RedspaceState.Stable)]
    [TestCase(29.99f, RedspaceState.Stable)]
    [TestCase(30f, RedspaceState.Unstable)]
    [TestCase(59.9f, RedspaceState.Unstable)]
    [TestCase(60f, RedspaceState.Critical)]
    [TestCase(84.9f, RedspaceState.Critical)]
    [TestCase(85f, RedspaceState.Breach)]
    [TestCase(100f, RedspaceState.Breach)]
    public void GetState_MatchesDefaultBoundaries(float level, RedspaceState expected)
    {
        var thresholds = new RedspaceThresholdsPrototype();
        Assert.That(thresholds.GetState(level), Is.EqualTo(expected));
    }

    [Test]
    public void Hysteresis_HoldsStateJustBelowBoundary()
    {
        var thresholds = new RedspaceThresholdsPrototype { Hysteresis = 1f };
        Assert.That(thresholds.GetState(59.5f, RedspaceState.Critical), Is.EqualTo(RedspaceState.Critical));
    }

    [Test]
    public void Hysteresis_DropsWhenFarEnoughBelow()
    {
        var thresholds = new RedspaceThresholdsPrototype { Hysteresis = 1f };
        Assert.That(thresholds.GetState(58.9f, RedspaceState.Critical), Is.EqualTo(RedspaceState.Unstable));
    }

    [Test]
    public void Hysteresis_DoesNotDelayRisingTransition()
    {
        var thresholds = new RedspaceThresholdsPrototype { Hysteresis = 1f };
        Assert.That(thresholds.GetState(60f, RedspaceState.Unstable), Is.EqualTo(RedspaceState.Critical));
    }
}
