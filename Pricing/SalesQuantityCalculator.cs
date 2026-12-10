using ProfiteerHelper.Models;

namespace ProfiteerHelper.Pricing;

internal sealed record MarketSale(long Timestamp, int Quantity, uint WorldId, bool Hq);

internal static class SalesQuantityCalculator
{
    internal const int DaySeconds = 24 * 60 * 60;

    internal static IEnumerable<int> GetEligibleQuantities(IEnumerable<MarketSale> sales, IReadOnlySet<uint> activeWorlds,
        bool isHq, long endsAt)
    {
        var startsAt = endsAt - DaySeconds;
        foreach (var sale in sales)
        {
            if (sale.Hq != isHq || sale.Quantity <= 0 || sale.Timestamp < startsAt ||
                sale.Timestamp > endsAt || !activeWorlds.Contains(sale.WorldId))
            {
                continue;
            }

            yield return sale.Quantity;
        }
    }

    internal static SalesSummary Summarize(List<int> quantities)
    {
        if (quantities.Count == 0)
            return new SalesSummary(0, null);

        quantities.Sort();
        // For an even count, use the lower middle stack size as it appears in a real sale.
        return new SalesSummary(quantities.Count, quantities[(quantities.Count - 1) / 2]);
    }
}
