// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using System;
using System.Collections.Generic;
using Content.Shared.DeadSpace._Soyuz.Redspace;
using NUnit.Framework;

namespace Content.Tests.DeadSpace._Soyuz.Redspace;

[TestFixture]
[TestOf(typeof(RedspaceEventSelector))]
public sealed class RedspaceEventFilterTest
{
    private static readonly TimeSpan Now = TimeSpan.FromMinutes(30);
    private static readonly Dictionary<RedspaceEventPrototype, TimeSpan> NoCooldowns = new();

    private static RedspaceEventPrototype Event(float min, float max = 100f, float weight = 1f)
    {
        return new RedspaceEventPrototype { MinInstability = min, MaxInstability = max, Weight = weight };
    }

    [Test]
    public void BelowMinimum_IsNotEligible()
    {
        Assert.That(RedspaceEventSelector.IsEligible(Event(30f), 29.9f), Is.False);
    }

    [Test]
    public void AtMinimumAndAbove_IsEligible()
    {
        var proto = Event(30f);
        Assert.That(RedspaceEventSelector.IsEligible(proto, 30f), Is.True);
        Assert.That(RedspaceEventSelector.IsEligible(proto, 100f), Is.True);
    }

    [Test]
    public void AboveMaximum_IsNotEligible()
    {
        Assert.That(RedspaceEventSelector.IsEligible(Event(30f, 60f), 60.1f), Is.False);
    }

    [Test]
    public void ZeroWeight_IsNotEligible()
    {
        Assert.That(RedspaceEventSelector.IsEligible(Event(0f, 100f, 0f), 50f), Is.False);
    }

    [Test]
    public void Candidates_FilterByLevelRange()
    {
        var low = Event(0f, 20f);
        var mid = Event(30f, 60f);
        var high = Event(60f);

        var result = RedspaceEventSelector.GetCandidates(new[] { low, mid, high }, 40f, Now, NoCooldowns);

        Assert.That(result, Is.EquivalentTo(new[] { mid }));
    }

    [Test]
    public void Candidates_SkipEventsOnCooldown()
    {
        var onCooldown = Event(0f);
        var ready = Event(0f);
        var cooldowns = new Dictionary<RedspaceEventPrototype, TimeSpan>
        {
            [onCooldown] = Now + TimeSpan.FromMinutes(1),
        };

        var result = RedspaceEventSelector.GetCandidates(new[] { onCooldown, ready }, 50f, Now, cooldowns);

        Assert.That(result, Is.EquivalentTo(new[] { ready }));
    }

    [Test]
    public void Candidates_IncludeEventsWhoseCooldownExpired()
    {
        var proto = Event(0f);
        var cooldowns = new Dictionary<RedspaceEventPrototype, TimeSpan> { [proto] = Now };

        var result = RedspaceEventSelector.GetCandidates(new[] { proto }, 50f, Now, cooldowns);

        Assert.That(result, Is.EquivalentTo(new[] { proto }));
    }

    [Test]
    public void PickWeighted_RespectsWeights()
    {
        var light = Event(0f, 100f, 1f);
        var heavy = Event(0f, 100f, 3f);
        var candidates = new[] { light, heavy };

        Assert.That(RedspaceEventSelector.PickWeighted(candidates, 0.1f), Is.SameAs(light));
        Assert.That(RedspaceEventSelector.PickWeighted(candidates, 0.5f), Is.SameAs(heavy));
        Assert.That(RedspaceEventSelector.PickWeighted(candidates, 0.999f), Is.SameAs(heavy));
    }

    [Test]
    public void PickWeighted_EmptyList_ReturnsNull()
    {
        Assert.That(RedspaceEventSelector.PickWeighted(Array.Empty<RedspaceEventPrototype>(), 0.5f), Is.Null);
    }
}
