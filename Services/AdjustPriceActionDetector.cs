namespace ProfiteerHelper.Services;

public enum AdjustPriceActionState
{
    NotReady,
    Available,
    Unavailable,
}

public readonly record struct AdjustPriceActionDetection(
    AdjustPriceActionState State,
    int EntryIndex);

public static class AdjustPriceActionDetector
{
    public static AdjustPriceActionDetection Detect(
        string expectedText,
        IReadOnlyList<string?> entries)
    {
        if (string.IsNullOrWhiteSpace(expectedText) || entries.Count == 0)
        {
            return new(AdjustPriceActionState.NotReady, -1);
        }

        var hasReadableEntry = false;
        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            if (string.IsNullOrEmpty(entry))
            {
                continue;
            }

            hasReadableEntry = true;
            if (string.Equals(entry, expectedText, StringComparison.Ordinal))
            {
                return new(AdjustPriceActionState.Available, index);
            }
        }

        return new(
            hasReadableEntry
                ? AdjustPriceActionState.Unavailable
                : AdjustPriceActionState.NotReady,
            -1);
    }
}
