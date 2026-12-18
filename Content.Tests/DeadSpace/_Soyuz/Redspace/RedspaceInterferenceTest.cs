// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Shared.DeadSpace._Soyuz.Redspace;
using NUnit.Framework;

namespace Content.Tests.DeadSpace._Soyuz.Redspace;

[TestFixture]
[TestOf(typeof(RedspaceInterferenceMath))]
public sealed class RedspaceInterferenceTest
{
    private static RedspaceInterferenceEntry Entry(float miss, float random, float anomaly)
    {
        return new RedspaceInterferenceEntry
        {
            TeleporterMiss = miss,
            TeleporterRandom = random,
            TeleporterAnomaly = anomaly,
        };
    }

    [Test]
    public void EmptyEntry_IsAlwaysNormal()
    {
        var entry = new RedspaceInterferenceEntry();

        Assert.That(RedspaceInterferenceMath.ChooseTeleportOutcome(entry, 0f), Is.EqualTo(RedspaceTeleportOutcome.Normal));
        Assert.That(RedspaceInterferenceMath.ChooseTeleportOutcome(entry, 0.999f), Is.EqualTo(RedspaceTeleportOutcome.Normal));
    }

    [TestCase(0.05f, RedspaceTeleportOutcome.Miss)]
    [TestCase(0.15f, RedspaceTeleportOutcome.Random)]
    [TestCase(0.25f, RedspaceTeleportOutcome.Anomaly)]
    [TestCase(0.35f, RedspaceTeleportOutcome.Normal)]
    public void Roll_MapsToOutcomeBands(float roll, RedspaceTeleportOutcome expected)
    {
        var entry = Entry(0.1f, 0.1f, 0.1f);

        Assert.That(RedspaceInterferenceMath.ChooseTeleportOutcome(entry, roll), Is.EqualTo(expected));
    }

    [Test]
    public void NegativeChances_AreIgnored()
    {
        var entry = Entry(-1f, -1f, -1f);

        Assert.That(RedspaceInterferenceMath.ChooseTeleportOutcome(entry, 0f), Is.EqualTo(RedspaceTeleportOutcome.Normal));
    }

    [Test]
    public void MissingState_HasNoInterference()
    {
        var component = new RedspaceInterferenceComponent();
        component.States[RedspaceState.Critical] = new RedspaceInterferenceEntry { TelecomSendLoss = 0.1f };

        Assert.That(component.Get(RedspaceState.Stable), Is.Null);
        Assert.That(component.Get(RedspaceState.Critical)?.TelecomSendLoss, Is.EqualTo(0.1f));
    }
}
