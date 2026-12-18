// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Redspace;
using NUnit.Framework;

namespace Content.Tests.DeadSpace._Soyuz.Redspace;

[TestFixture]
[TestOf(typeof(RedspaceMath))]
public sealed class RedspaceDriftTest
{
    [Test]
    public void NetRate_WithoutGrowthFactors_AppliesDecay()
    {
        var rate = RedspaceMath.ComputeNetRate(0.5f, 0.2f, 0f, false);
        Assert.That(rate, Is.EqualTo(0.3f).Within(1e-5f));
    }

    [Test]
    public void NetRate_WithGrowthFactor_SkipsDecay()
    {
        var rate = RedspaceMath.ComputeNetRate(0.5f, 0.2f, 1f, true);
        Assert.That(rate, Is.EqualTo(1.5f).Within(1e-5f));
    }

    [Test]
    public void NetRate_NegativeModifiers_CanReverseDrift()
    {
        var rate = RedspaceMath.ComputeNetRate(0.5f, 0.2f, -2f, false);
        Assert.That(rate, Is.EqualTo(-1.7f).Within(1e-5f));
    }

    [Test]
    public void Advance_OneMinute_AddsRate()
    {
        Assert.That(RedspaceMath.Advance(10f, 0.5f, 60f), Is.EqualTo(10.5f).Within(1e-5f));
    }

    [Test]
    public void Advance_ClampsToMax()
    {
        Assert.That(RedspaceMath.Advance(99f, 60f, 60f), Is.EqualTo(100f));
    }

    [Test]
    public void Advance_ClampsToZero()
    {
        Assert.That(RedspaceMath.Advance(0.1f, -60f, 60f), Is.EqualTo(0f));
    }
}
