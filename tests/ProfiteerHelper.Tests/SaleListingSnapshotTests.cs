using ProfiteerHelper.Models;

namespace ProfiteerHelper.Tests;

public sealed class SaleListingSnapshotTests
{
    private static readonly SaleListingSnapshot Listing = new(42, 100, 1, 0, 10, "Ore", false, false, 99, 200);

    [Fact]
    public void AListingRemainsIdentifiableAfterTheGameReordersTheList()
    {
        Assert.True(Listing.MatchesListing(Listing with { VisualIndex = 4 }));
        Assert.True((Listing with { ListingId = 0 }).MatchesListing(Listing));
    }

    [Fact]
    public void TheSameItemOnAnotherRetainerOrInAnotherSlotIsADifferentListing()
    {
        Assert.False(Listing.MatchesListing(Listing with { RetainerId = 101 }));
        Assert.False(Listing.MatchesListing(Listing with { ContainerIndex = 2 }));
    }

    [Fact]
    public void ReplacedStacksDoNotMatchTheOriginalListing()
    {
        Assert.False(Listing.MatchesListing(Listing with { ListingId = 43 }));
        Assert.False(Listing.MatchesListing(Listing with { Quantity = 50 }));
        Assert.False(Listing.MatchesListing(Listing with { IsHq = true }));
    }
}
