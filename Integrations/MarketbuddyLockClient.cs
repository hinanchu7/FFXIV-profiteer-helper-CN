using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;

namespace ProfiteerHelper.Integrations;

public sealed class MarketbuddyLockClient : IDisposable
{
    private const string Owner = "ProfiteerHelper";

    private readonly ICallGateSubscriber<string, bool> lockSubscriber;
    private readonly ICallGateSubscriber<string, bool> unlockSubscriber;
    private readonly ICallGateSubscriber<string, bool> isLockedSubscriber;
    private readonly IPluginLog log;
    private bool acquired;

    public bool Acquired => acquired;

    public MarketbuddyLockClient(IDalamudPluginInterface pluginInterface, IPluginLog log)
    {
        this.log = log;
        lockSubscriber = pluginInterface.GetIpcSubscriber<string, bool>("Marketbuddy.Lock");
        unlockSubscriber = pluginInterface.GetIpcSubscriber<string, bool>("Marketbuddy.Unlock");
        isLockedSubscriber = pluginInterface.GetIpcSubscriber<string, bool>("Marketbuddy.IsLocked");
    }

    public bool TryAcquire()
    {
        if (acquired)
        {
            return true;
        }

        try
        {
            acquired = lockSubscriber.InvokeFunc(Owner) || isLockedSubscriber.InvokeFunc(Owner);
            return acquired;
        }
        catch
        {
            // Marketbuddy is optional.
            return false;
        }
    }

    public void Release()
    {
        if (!acquired)
        {
            return;
        }

        try
        {
            unlockSubscriber.InvokeFunc(Owner);
        }
        catch (Exception ex)
        {
            log.Warning(ex, "Failed to release the Marketbuddy automation lock.");
        }
        finally
        {
            acquired = false;
        }
    }

    public void Dispose()
        => Release();
}
