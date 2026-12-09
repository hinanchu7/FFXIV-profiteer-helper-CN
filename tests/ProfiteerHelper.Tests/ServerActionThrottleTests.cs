using ProfiteerHelper.Services;

namespace ProfiteerHelper.Tests;

public sealed class ServerActionThrottleTests
{
    [Fact]
    public void AllowsTheFirstConfirmationImmediately()
    {
        var throttle = new ServerActionThrottle(() => 0);
        Assert.True(throttle.CanAct());
    }

    [Fact]
    public void RequiresFourSecondsBetweenConfirmations()
    {
        long now = 10_000;
        var throttle = new ServerActionThrottle(() => now);
        throttle.Mark();

        now += 3_999;
        Assert.False(throttle.CanAct());

        now++;
        Assert.True(throttle.CanAct());
    }

    [Fact]
    public void StartsANewWaitAfterEachConfirmation()
    {
        long now = 0;
        var throttle = new ServerActionThrottle(() => now);
        throttle.Mark();
        now = 12_000;
        Assert.True(throttle.CanAct());

        throttle.Mark();
        Assert.False(throttle.CanAct());
        now += 4_000;
        Assert.True(throttle.CanAct());
    }
}
