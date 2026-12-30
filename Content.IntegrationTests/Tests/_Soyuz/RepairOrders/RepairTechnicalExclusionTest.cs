// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT

using Content.Server.DeadSpace._Soyuz.RepairOrders;
using Content.Shared.DeadSpace._Soyuz.RepairOrders;

namespace Content.IntegrationTests.Tests._Soyuz.RepairOrders;

[TestFixture]
public sealed class RepairTechnicalExclusionTest
{
    [TestCase(0, 1000, 1100)]
    [TestCase(1, 1000, 1100)]
    [TestCase(9, 1000, 1100)]
    [TestCase(10, 990, 1089)]
    [TestCase(19, 990, 1089)]
    [TestCase(20, 980, 1078)]
    [TestCase(100, 900, 990)]
    [TestCase(999, 10, 11)]
    [TestCase(1000, 0, 0)]
    [TestCase(1001, 0, 0)]
    public void EveryTenthExclusionPenaltyAndRewardBudget(int count, int expectedPoints, int expectedReward)
    {
        var totals = new RepairExclusionTotals(count, count * 2, 500, 1000);

        Assert.That(totals.PenaltyPercent, Is.EqualTo(Math.Min(100, count / 10)));
        Assert.That(totals.FinalPoints, Is.EqualTo(expectedPoints));
        Assert.That(
            RepairOrderRewardBudget.ForSuccessfulCompletion(totals.FinalPoints),
            Is.EqualTo(expectedReward));
        Assert.That(
            RepairOrderRewardBudget.ForExpiration(totals.FinalPoints),
            Is.EqualTo(expectedReward / 2));
    }

    [TestCase(800, 30, 776)]
    [TestCase(820, 40, 787)]
    public void PenaltyUsesExactIntegerFloor(int raw, int count, int expected)
        => Assert.That(
            RepairTechnicalExclusion.FinalPoints(raw, count),
            Is.EqualTo(expected));

    [Test]
    public void CostCapIsIndependentFromCount()
    {
        var max = RepairTechnicalExclusion.MaxWaivedPoints(1001);

        Assert.That(max, Is.EqualTo(500));
        Assert.That(RepairTechnicalExclusion.CanAdd(0, max, 100), Is.True);
        Assert.That(RepairTechnicalExclusion.CanAdd(450, max, 50), Is.True);
        Assert.That(RepairTechnicalExclusion.CanAdd(450, max, 51), Is.False);
        Assert.That(RepairTechnicalExclusion.CanAdd(0, max, 0), Is.False);
        Assert.That(RepairTechnicalExclusion.CanAdd(int.MaxValue, max, 1), Is.False);

        Assert.That(
            new RepairExclusionTotals(1, 500, max, 1000).FinalPoints,
            Is.EqualTo(1000));

        Assert.That(
            new RepairExclusionTotals(10, 100, max, 1000).FinalPoints,
            Is.EqualTo(990));
    }
}
