using ProfiteerHelper.Models;

namespace ProfiteerHelper.Pricing;

internal sealed record MarketSale(long Timestamp, int Quantity, uint WorldId, bool Hq);

internal static class SalesQuantityCalculator
{
    internal const int DaySeconds = 24 * 60 * 60;

    internal static SalesTotals Count(IEnumerable<MarketSale> sales, IReadOnlySet<uint> activeWorlds,
        bool isHq, long endsAt)
    {
        var startsAt = endsAt - DaySeconds;
        var units = 0L;
        var transactions = 0;
        foreach (var sale in sales)
        {
            if (sale.Hq != isHq || sale.Quantity <= 0 || sale.Timestamp < startsAt ||
                sale.Timestamp > endsAt || !activeWorlds.Contains(sale.WorldId))
            {
                continue;
            }

            units += sale.Quantity;
            transactions++;
        }
        return new SalesTotals(units, transactions);
    }
}
