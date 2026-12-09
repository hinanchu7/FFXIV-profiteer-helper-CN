using ProfiteerHelper.Models;
using ProfiteerHelper.Pricing;

namespace ProfiteerHelper.Tests;

public sealed class SalesQuantityCalculatorTests
{
    [Theory]
    [InlineData(501, 10, 51)]
    [InlineData(500, 10, 50)]
    [InlineData(1, 1, 1)]
    [InlineData(0, 0, null)]
    public void RoundsThePerSaleQuantityUp(long units, int transactions, int? expected)
        => Assert.Equal(expected, new SalesTotals(units, transactions).RoundedQuantity);

    [Fact]
    public void UsesEverySaleAcrossCentersInsteadOfAveragingCenterAverages()
    {
        var allSales = new SalesTotals(99, 1)
            .Add(new SalesTotals(90, 9))
            .Add(default)
            .Add(default);

        Assert.Equal(10, allSales.Transactions);
        Assert.Equal(19, allSales.RoundedQuantity);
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

        var nq = SalesQuantityCalculator.Count(sales, worlds, isHq: false, now);
        var hq = SalesQuantityCalculator.Count(sales, worlds, isHq: true, now);

        Assert.Equal(new SalesTotals(101, 2), nq);
        Assert.Equal(51, nq.RoundedQuantity);
        Assert.Equal(new SalesTotals(70, 1), hq);
    }
}
