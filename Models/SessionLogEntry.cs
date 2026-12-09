namespace ProfiteerHelper.Models;

public enum SessionLogLevel
{
    Info,
    Success,
    Preview,
    Skipped,
    Error,
}

public sealed record SessionLogEntry(
    DateTimeOffset Timestamp,
    SessionLogLevel Level,
    string RetainerName,
    string ItemName,
    bool IsHq,
    uint? OldPrice,
    uint? CompetitorPrice,
    uint? TargetPrice,
    string Message,
    MarketQuote? Quote = null);

public sealed class RepricingSummary
{
    public int Updated { get; private set; }
    public int Previewed { get; private set; }
    public int Unchanged { get; private set; }
    public int Skipped { get; private set; }
    public int Errors { get; private set; }

    public void Reset()
    {
        Updated = 0;
        Previewed = 0;
        Unchanged = 0;
        Skipped = 0;
        Errors = 0;
    }

    public void Count(SessionLogLevel level)
    {
        switch (level)
        {
            case SessionLogLevel.Success:
                Updated++;
                break;
            case SessionLogLevel.Preview:
                Previewed++;
                break;
            case SessionLogLevel.Skipped:
                Skipped++;
                break;
            case SessionLogLevel.Error:
                Errors++;
                break;
        }
    }

    public void CountUnchanged()
        => Unchanged++;
}
