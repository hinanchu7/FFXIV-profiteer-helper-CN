using ProfiteerHelper.Models;

namespace ProfiteerHelper.Pricing;

public static class PriceCalculator
{
    public static PriceDecision Calculate(
        uint currentPrice,
        uint minimumUnitPrice,
        MarketQuoteResult result)
    {
        if (result.UnavailableCenters.Count > 0)
            return new(PriceDecisionKind.Unavailable, result.Lowest, null, result.UnavailableCenters);

        if (result.Lowest is not { UnitPrice: > 0 } lowest)
            return new(PriceDecisionKind.NoEligibleCompetitor, null, null, []);

        var targetPrice = lowest.UnitPrice - 1;
        if (targetPrice < Math.Max(1u, minimumUnitPrice))
            return new(PriceDecisionKind.BelowMinimum, lowest, targetPrice, []);

        var kind = targetPrice == currentPrice ? PriceDecisionKind.Unchanged : PriceDecisionKind.Update;
        return new(kind, lowest, targetPrice, []);
    }
}
