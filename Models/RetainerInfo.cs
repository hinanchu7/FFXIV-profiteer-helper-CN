namespace ProfiteerHelper.Models;

public sealed record RetainerInfo(
    ulong Id,
    string Name,
    int MarketItemCount,
    bool Available);
