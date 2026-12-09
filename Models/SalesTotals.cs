namespace ProfiteerHelper.Models;

public readonly record struct SalesTotals(long Units, int Transactions)
{
    public int? RoundedQuantity => Transactions > 0 && Units > 0
        ? (int)(1 + (Units - 1) / Transactions)
        : null;

    internal SalesTotals Add(SalesTotals other)
        => new(Units + other.Units, Transactions + other.Transactions);
}
