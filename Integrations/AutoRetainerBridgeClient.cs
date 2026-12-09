using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;

namespace ProfiteerHelper.Integrations;

public sealed class AutoRetainerBridgeClient : IDisposable
{
    public const int RequiredProtocolVersion = 1;
    public const string ClientId = "ProfiteerHelper";

    private const string ProtocolVersionIpc = "AutoRetainer.CN.RetainerPricing.ProtocolVersion";
    private const string StartJobIpc = "AutoRetainer.CN.RetainerPricing.StartJob";
    private const string CancelJobIpc = "AutoRetainer.CN.RetainerPricing.CancelJob";
    private const string HeartbeatIpc = "AutoRetainer.CN.RetainerPricing.Heartbeat";
    private const string CompleteRetainerIpc = "AutoRetainer.CN.RetainerPricing.CompleteRetainer";
    private const string RetainerReadyIpc = "AutoRetainer.CN.RetainerPricing.RetainerReady";
    private const string JobEndedIpc = "AutoRetainer.CN.RetainerPricing.JobEnded";

    private readonly ICallGateSubscriber<int> protocolVersion;
    private readonly ICallGateSubscriber<string, string, ulong[], int> startJob;
    private readonly ICallGateSubscriber<string, string, bool> cancelJob;
    private readonly ICallGateSubscriber<string, string, ulong, bool> heartbeat;
    private readonly ICallGateSubscriber<string, string, ulong, bool> completeRetainer;
    private readonly ICallGateSubscriber<string, string, ulong, string, object> retainerReady;
    private readonly ICallGateSubscriber<string, string, int, object> jobEnded;
    private readonly IPluginLog log;

    public event Action<string, string, ulong, string>? RetainerReady;
    public event Action<string, string, int>? JobEnded;

    public AutoRetainerBridgeClient(IDalamudPluginInterface pluginInterface, IPluginLog log)
    {
        this.log = log;
        protocolVersion = pluginInterface.GetIpcSubscriber<int>(ProtocolVersionIpc);
        startJob = pluginInterface.GetIpcSubscriber<string, string, ulong[], int>(StartJobIpc);
        cancelJob = pluginInterface.GetIpcSubscriber<string, string, bool>(CancelJobIpc);
        heartbeat = pluginInterface.GetIpcSubscriber<string, string, ulong, bool>(HeartbeatIpc);
        completeRetainer = pluginInterface.GetIpcSubscriber<string, string, ulong, bool>(CompleteRetainerIpc);
        retainerReady = pluginInterface.GetIpcSubscriber<string, string, ulong, string, object>(RetainerReadyIpc);
        jobEnded = pluginInterface.GetIpcSubscriber<string, string, int, object>(JobEndedIpc);

        retainerReady.Subscribe(OnRetainerReady);
        jobEnded.Subscribe(OnJobEnded);
    }

    public bool TryGetProtocolVersion(out int version)
    {
        try
        {
            version = protocolVersion.InvokeFunc();
            return true;
        }
        catch
        {
            version = 0;
            return false;
        }
    }

    public int Start(string jobId, ulong[] retainerIds)
    {
        try
        {
            return startJob.InvokeFunc(ClientId, jobId, retainerIds);
        }
        catch (Exception ex)
        {
            log.Warning(ex, "Failed to start an AutoRetainer-CN pricing job.");
            return -1;
        }
    }

    public bool SendHeartbeat(string jobId, ulong retainerId)
    {
        try
        {
            return heartbeat.InvokeFunc(ClientId, jobId, retainerId);
        }
        catch (Exception ex)
        {
            log.Warning(ex, "AutoRetainer-CN pricing heartbeat failed.");
            return false;
        }
    }

    public bool Complete(string jobId, ulong retainerId)
    {
        try
        {
            return completeRetainer.InvokeFunc(ClientId, jobId, retainerId);
        }
        catch (Exception ex)
        {
            log.Warning(ex, "Failed to complete the active retainer pricing step.");
            return false;
        }
    }

    public bool Cancel(string jobId)
    {
        try
        {
            return cancelJob.InvokeFunc(ClientId, jobId);
        }
        catch (Exception ex)
        {
            log.Warning(ex, "Failed to cancel the AutoRetainer-CN pricing job.");
            return false;
        }
    }

    private void OnRetainerReady(string clientId, string jobId, ulong retainerId, string retainerName)
        => RetainerReady?.Invoke(clientId, jobId, retainerId, retainerName);

    private void OnJobEnded(string clientId, string jobId, int resultCode)
        => JobEnded?.Invoke(clientId, jobId, resultCode);

    public void Dispose()
    {
        retainerReady.Unsubscribe(OnRetainerReady);
        jobEnded.Unsubscribe(OnJobEnded);
    }
}
