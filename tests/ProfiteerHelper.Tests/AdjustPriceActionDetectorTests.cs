using ProfiteerHelper.Services;

namespace ProfiteerHelper.Tests;

public sealed class AdjustPriceActionDetectorTests
{
    [Fact]
    public void DetectsLocalizedAdjustPriceEntry()
    {
        string?[] entries = ["查看物品", "调整价格", "撤下市场"];

        var result = AdjustPriceActionDetector.Detect("调整价格", entries);

        Assert.Equal(AdjustPriceActionState.Available, result.State);
        Assert.Equal(1, result.EntryIndex);
    }

    [Fact]
    public void TreatsPopulatedMenuWithoutAdjustPriceAsUnavailable()
    {
        string?[] entries = ["查看物品", "撤下市场"];

        var result = AdjustPriceActionDetector.Detect("调整价格", entries);

        Assert.Equal(AdjustPriceActionState.Unavailable, result.State);
        Assert.Equal(-1, result.EntryIndex);
    }

    [Fact]
    public void WaitsForMenuTextToBecomeReadable()
    {
        string?[] entries = [null, string.Empty];

        var result = AdjustPriceActionDetector.Detect("调整价格", entries);

        Assert.Equal(AdjustPriceActionState.NotReady, result.State);
        Assert.Equal(-1, result.EntryIndex);
    }
}
