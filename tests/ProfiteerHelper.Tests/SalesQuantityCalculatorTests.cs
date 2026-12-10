using ProfiteerHelper.Models;
using ProfiteerHelper.Pricing;

namespace ProfiteerHelper.Tests;

public sealed class SalesQuantityCalculatorTests
{
    [Theory]
    [InlineData(new int[] { 10, 99, 10, 10, 10 }, 10)]
    [InlineData(new int[] { 99, 50, 80, 1 }, 50)]
    [InlineData(new int[] { 1 }, 1)]
    [InlineData(new int[] { }, null)]
    public void UsesAnObservedStackSizeAtTheLowerMedian(int[] quantities, int? expected)
        => Assert.Equal(new SalesSummary(quantities.Length, expected),
            SalesQuantityCalculator.Summarize(quantities.ToList()));

    [Fact]
    public void PoolsTransactionsAcrossCentersWithUnequalSaleCounts()
    {
        const long now = 1_800_000_000;
        var quantities = new List<int>();
        quantities.AddRange(SalesQuantityCalculator.GetEligibleQuantities(
            [new(now, 99, 1, false)], new HashSet<uint> { 1 }, isHq: false, now));
        quantities.AddRange(SalesQuantityCalculator.GetEligibleQuantities(
            Enumerable.Repeat(new MarketSale(now, 10, 2, false), 9),
            new HashSet<uint> { 2 }, isHq: false, now));

        Assert.Equal(new SalesSummary(10, 10), SalesQuantityCalculator.Summarize(quantities));
    }

    [Fact]
    public void CountsOnlyValidSalesOfTheRequestedQualityInTheLast24Hours()
    {
        const long now = 1_800_000_000;
        const long start = now - SalesQuantityCalculator.DaySeconds;
        MarketSale[] sales =
        [
            new(start, 50, 1, false),
            new(now, 51, 2, false),
            new(start - 1, 99, 1, false),
            new(now + 1, 99, 1, false),
            new(now, 99, 3, false),
            new(now, 0, 1, false),
            new(now, 70, 1, true),
        ];
        var worlds = new HashSet<uint> { 1, 2 };

        var nq = SalesQuantityCalculator.GetEligibleQuantities(sales, worlds, isHq: false, now);
        var hq = SalesQuantityCalculator.GetEligibleQuantities(sales, worlds, isHq: true, now);

        Assert.Equal([50, 51], nq);
        Assert.Equal([70], hq);
    }
}
