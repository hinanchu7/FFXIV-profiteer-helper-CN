namespace ProfiteerHelper.Models;

public readonly record struct ItemQuality(uint ItemId, bool IsHq);

public sealed record MarketQuote(uint UnitPrice, string DataCenter, string WorldName, DateTimeOffset? UploadedAt);

public sealed record MarketQuoteResult(MarketQuote? Lowest, IReadOnlyList<string> UnavailableCenters)
{
    public static MarketQuoteResult Unavailable { get; } = new(null, ["Universalis"]);
}
