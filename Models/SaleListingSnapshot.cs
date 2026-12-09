namespace ProfiteerHelper.Models;

public sealed record SaleListingSnapshot(
    ulong ListingId,
    ulong RetainerId,
    ushort ContainerIndex,
    int VisualIndex,
    uint ItemId,
    string ItemName,
    bool IsHq,
    bool IsMannequin,
    int Quantity,
    uint CurrentPrice)
{
    public bool MatchesItemAtSlot(SaleListingSnapshot other)
        => RetainerId == other.RetainerId && ContainerIndex == other.ContainerIndex &&
           ItemId == other.ItemId && IsHq == other.IsHq && Quantity == other.Quantity;

    public bool MatchesListing(SaleListingSnapshot other)
        => MatchesItemAtSlot(other) &&
           (ListingId == 0 || other.ListingId == 0 || ListingId == other.ListingId);
}

public readonly record struct SellDialogSnapshot(
    nint Address, string ItemName, bool IsHq, int UnitPrice, int? Quantity = null)
{
    public bool Matches(string name, bool isHq)
        => IsHq == isHq && string.Equals(ItemName, name, StringComparison.Ordinal);
}
