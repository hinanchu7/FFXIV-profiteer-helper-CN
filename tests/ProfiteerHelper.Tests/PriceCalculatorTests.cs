using ProfiteerHelper.Models;
using ProfiteerHelper.Pricing;

namespace ProfiteerHelper.Tests;

public sealed class PriceCalculatorTests
{
    [Theory]
    [InlineData(50, 100, 1, PriceDecisionKind.Update, 99)]
    [InlineData(150, 100, 1, PriceDecisionKind.Update, 99)]
    [InlineData(99, 100, 1, PriceDecisionKind.Unchanged, 99)]
    [InlineData(700, 601, 600, PriceDecisionKind.Update, 600)]
    [InlineData(700, 600, 600, PriceDecisionKind.BelowMinimum, 599)]
    [InlineData(50, 1, 1, PriceDecisionKind.BelowMinimum, 0)]
    public void SubtractsOneAndAppliesTheFloor(
        uint currentPrice, uint competitorPrice, uint minimumUnitPrice,
        PriceDecisionKind expectedKind, uint expectedTarget)
    {
        var decision = PriceCalculator.Calculate(currentPrice, minimumUnitPrice, new(Quote(competitorPrice), []));

        Assert.Equal(expectedKind, decision.Kind);
        Assert.Equal(expectedTarget, decision.TargetPrice);
    }

    [Fact]
    public void SkipsIncompleteMarketEvenWhenAnotherCenterReturnedAQuote()
    {
        var decision = PriceCalculator.Calculate(100, 1, new(Quote(50), ["莫古力"]));

        Assert.Equal(PriceDecisionKind.Unavailable, decision.Kind);
        Assert.Null(decision.TargetPrice);
        Assert.Equal("莫古力", Assert.Single(decision.UnavailableCenters));
    }

    [Fact]
    public void SkipsWhenNoCompetitorIsEligible()
    {
        var decision = PriceCalculator.Calculate(777, 1, new(null, []));

        Assert.Equal(PriceDecisionKind.NoEligibleCompetitor, decision.Kind);
        Assert.Null(decision.TargetPrice);
    }

    private static MarketQuote Quote(uint price) => new(price, "陆行鸟", "拉诺西亚", null);
}
