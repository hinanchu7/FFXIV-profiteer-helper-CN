namespace ProfiteerHelper.Models;

public enum PriceDecisionKind
{
    Update,
    Unchanged,
    NoEligibleCompetitor,
    BelowMinimum,
    Unavailable,
}

public readonly record struct PriceDecision(
    PriceDecisionKind Kind,
    MarketQuote? Quote,
    uint? TargetPrice,
    IReadOnlyList<string> UnavailableCenters);
