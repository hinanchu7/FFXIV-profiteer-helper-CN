using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.Command;
using Dalamud.IoC;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ProfiteerHelper.Configuration;
using ProfiteerHelper.Integrations;
using ProfiteerHelper.Pricing;
using ProfiteerHelper.Services;
using ProfiteerHelper.Windows;

namespace ProfiteerHelper;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/profiteer";
    private static readonly string[] SaleWindows = ["RetainerSellList", "RetainerSell"];

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;
    [PluginService] internal static IContextMenu ContextMenu { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windowSystem = new("profiteer-helper");
    private readonly MainWindow mainWindow;
    private readonly MarketbuddyLockClient marketbuddy;
    private readonly UniversalisClient universalis = new();
    private readonly NewListingAutoFill autoFill;

    internal PluginConfiguration Configuration { get; }
    internal RetainerDataReader DataReader { get; }
    internal AddonInteractionService Addons { get; }
    internal AutoRetainerBridgeClient Bridge { get; }
    internal RepricingController Controller { get; }

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as PluginConfiguration ?? new PluginConfiguration();
        Configuration.Normalize();
        if (Configuration.Upgrade())
            SaveConfiguration();

        DataReader = new RetainerDataReader(GameGui, DataManager, Log);
        Addons = new AddonInteractionService(GameGui, DataManager, Log);
        Bridge = new AutoRetainerBridgeClient(PluginInterface, Log);
        marketbuddy = new MarketbuddyLockClient(PluginInterface, Log);
        Controller = new RepricingController(
            Configuration,
            PlayerState,
            ClientState,
            Condition,
            universalis,
            Log,
            DataReader,
            Addons,
            Bridge,
            marketbuddy);
        autoFill = new NewListingAutoFill(AddonLifecycle, ContextMenu, ChatGui, PlayerState, Condition,
            Configuration, Addons, DataReader, universalis, Controller);

        mainWindow = new MainWindow(this);
        windowSystem.AddWindow(mainWindow);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "打开 profiteer-helper / Open profiteer-helper.",
        });

        PluginInterface.UiBuilder.Draw += windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += OpenMainUi;
        PluginInterface.UiBuilder.OpenConfigUi += OpenMainUi;
        AddonLifecycle.RegisterListener(AddonEvent.PostSetup, SaleWindows, OnSaleWindowOpened);
        AddonLifecycle.RegisterListener(AddonEvent.PostShow, SaleWindows, OnSaleWindowOpened);
        Framework.Update += OnFrameworkUpdate;

        Log.Information("profiteer-helper initialized.");
    }

    internal void SaveConfiguration()
        => Configuration.Save(PluginInterface);

    public void OpenMainUi()
        => mainWindow.IsOpen = true;

    private void OnCommand(string command, string arguments)
        => mainWindow.Toggle();

    private void OnSaleWindowOpened(AddonEvent type, AddonArgs args)
    {
        if (!Controller.IsRunning)
            OpenMainUi();
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        try
        {
            Controller.Tick();
        }
        catch (Exception ex)
        {
            Controller.HandleUnhandledException(ex);
        }

        try
        {
            autoFill.Tick();
        }
        catch (Exception ex)
        {
            autoFill.CancelPending();
            Log.Error(ex, "New listing autofill failed.");
        }
    }

    public void Dispose()
    {
        AddonLifecycle.UnregisterListener(OnSaleWindowOpened);
        Framework.Update -= OnFrameworkUpdate;
        PluginInterface.UiBuilder.Draw -= windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= OpenMainUi;
        PluginInterface.UiBuilder.OpenConfigUi -= OpenMainUi;
        CommandManager.RemoveHandler(CommandName);

        windowSystem.RemoveAllWindows();
        autoFill.Dispose();
        Controller.Dispose();
        universalis.Dispose();
        Bridge.Dispose();
        marketbuddy.Dispose();
    }
}
