namespace ProfiteerHelper.Services;

internal sealed class ServerActionThrottle
{
    private const long ConfirmationIntervalMs = 4_000;
    private readonly Func<long> clockMilliseconds;
    private long? lastActionAt;

    public ServerActionThrottle(Func<long>? clockMilliseconds = null)
    {
        this.clockMilliseconds = clockMilliseconds ?? (() => Environment.TickCount64);
    }

    public bool CanAct()
        => lastActionAt == null || clockMilliseconds() - lastActionAt.Value >= ConfirmationIntervalMs;

    public void Mark() => lastActionAt = clockMilliseconds();
}
