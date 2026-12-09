using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using ProfiteerHelper.Configuration;
using ProfiteerHelper.Localization;
using ProfiteerHelper.Models;
using ProfiteerHelper.Pricing;

namespace ProfiteerHelper.Services;

internal sealed class NewListingAutoFill : IDisposable
{
    private const string SellAddon = AddonInteractionService.SellDialog;

    private readonly IAddonLifecycle lifecycle;
    private readonly IContextMenu contextMenu;
    private readonly IChatGui chat;
    private readonly IPlayerState player;
    private readonly ICondition condition;
    private readonly PluginConfiguration configuration;
    private readonly AddonInteractionService addons;
    private readonly RetainerDataReader dataReader;
    private readonly UniversalisClient universalis;
    private readonly RepricingController controller;

    private NewListing? menuItem;
    private NewListing? openedItem;
    private nint windowAddress;
    private long openedAt;
    private int? originalPrice;
    private int? originalQuantity;
    private CancellationTokenSource? cancellation;
    private Task<IReadOnlyDictionary<ItemQuality, MarketQuoteResult>>? lookup;

    internal NewListingAutoFill(IAddonLifecycle lifecycle, IContextMenu contextMenu, IChatGui chat,
        IPlayerState player, ICondition condition, PluginConfiguration configuration,
        AddonInteractionService addons, RetainerDataReader dataReader, UniversalisClient universalis,
        RepricingController controller)
    {
        this.lifecycle = lifecycle;
        this.contextMenu = contextMenu;
        this.chat = chat;
        this.player = player;
        this.condition = condition;
        this.configuration = configuration;
        this.addons = addons;
        this.dataReader = dataReader;
        this.universalis = universalis;
        this.controller = controller;

        contextMenu.OnMenuOpened += OnMenuOpened;
        lifecycle.RegisterListener(AddonEvent.PostSetup, SellAddon, OnSellOpened);
        lifecycle.RegisterListener(AddonEvent.PreFinalize, SellAddon, OnSellClosed);
    }

    private bool Enabled => (configuration.AutoFillNewListings || configuration.AutoFillNewListingQuantity)
        && !controller.IsRunning
        && player.IsLoaded && player.ContentId != 0
        && player.CurrentWorld.RowId == player.HomeWorld.RowId
        && condition[ConditionFlag.OccupiedSummoningBell];

    private void OnMenuOpened(IMenuOpenedArgs args)
    {
        menuItem = null;
        if (!Enabled || args.Target is not MenuTargetInventory target ||
            target.TargetItem is not { IsEmpty: false } item ||
            (InventoryType)item.ContainerType == InventoryType.RetainerMarket)
        {
            return;
        }

        var retainerId = dataReader.ActiveRetainerId;
        if (retainerId != 0 && item.BaseItemId != 0)
        {
            menuItem = new NewListing(new ItemQuality(item.BaseItemId, item.IsHq),
                dataReader.ResolveItemName(item.BaseItemId), player.ContentId, retainerId, (int)item.Quantity);
        }
    }

    private void OnSellOpened(AddonEvent type, AddonArgs args)
    {
        CancelPending();
        var item = menuItem;
        menuItem = null;
        if (item == null || !Enabled || !IsCurrent(item))
            return;

        openedItem = item;
        windowAddress = args.Addon.Address;
        openedAt = Environment.TickCount64;
    }

    private void OnSellClosed(AddonEvent type, AddonArgs args) => CancelPending();

    internal void Tick()
    {
        if (openedItem is not { } item)
            return;

        if (!Enabled || !IsCurrent(item))
        {
            CancelPending();
            return;
        }

        if (!addons.TryReadSellDialog(out var dialog) || dialog.Address != windowAddress ||
            !dialog.Matches(item.Name, item.Key.IsHq))
        {
            if (lookup != null || Environment.TickCount64 - openedAt >= 1_500)
            {
                if (lookup == null)
                    Print(Text("ListingItemUnverified"));
                CancelPending();
            }
            return;
        }

        if (lookup == null)
        {
            StartLookup(item, dialog);
            return;
        }

        if (!configuration.AutoFillNewListings || originalPrice != dialog.UnitPrice)
            originalPrice = null;
        if (!configuration.AutoFillNewListingQuantity || originalQuantity != dialog.Quantity)
            originalQuantity = null;

        if (originalPrice == null && originalQuantity == null)
        {
            CancelPending();
            return;
        }

        if (!lookup.IsCompleted)
            return;

        var result = lookup.IsCompletedSuccessfully
            ? lookup.Result.GetValueOrDefault(item.Key, MarketQuoteResult.Unavailable)
            : MarketQuoteResult.Unavailable;
        if (lookup.Exception is { } error)
            Plugin.Log.Warning(error, "Universalis lookup for the new listing failed.");

        var price = originalPrice;
        var quantity = originalQuantity;
        CancelPending();
        if (quantity is int expectedQuantity)
            ApplyQuantity(item, result, expectedQuantity);
        if (price is int expectedPrice && addons.TryReadSellDialog(out var current) &&
            current.Address == dialog.Address && current.Matches(item.Name, item.Key.IsHq) &&
            current.UnitPrice == expectedPrice)
        {
            ApplyPrice(item, result, expectedPrice);
        }
    }

    private void StartLookup(NewListing item, SellDialogSnapshot dialog)
    {
        var ownedRetainers = configuration.AutoFillNewListings ? dataReader.ReadRetainers() : [];
        if (configuration.AutoFillNewListings)
        {
            if (ownedRetainers.Any(retainer => retainer.Id == item.RetainerId))
                originalPrice = dialog.UnitPrice;
            else
                Print(Text("OwnRetainersUnavailable"));
        }

        if (configuration.AutoFillNewListingQuantity)
        {
            if (dialog.Quantity is > 0 && item.AvailableQuantity > 0)
                originalQuantity = dialog.Quantity;
            else
                Print(Text("QuantityUnchanged"));
        }

        if (originalPrice == null && originalQuantity == null)
        {
            CancelPending();
            return;
        }

        cancellation = new CancellationTokenSource();
        lookup = universalis.QueryAsync([item.Key], player.HomeWorld.RowId, ownedRetainers, cancellation.Token,
            includeRecentSales: originalQuantity.HasValue);
        Print(Format("CheckingNewListing", item.Name));
    }

    private void ApplyQuantity(NewListing item, MarketQuoteResult result, int original)
    {
        if (result.RecentSales is not { } sales)
        {
            Print(Text("QuantityHistoryUnavailable"));
            return;
        }
        if (sales.RoundedQuantity is not int suggested)
        {
            Print(Text("QuantityNoSales"));
            return;
        }

        var quantity = addons.SetListingQuantity(suggested, item.AvailableQuantity, original);
        Print(quantity is int applied
            ? Format("NewListingQuantity", sales.Transactions, suggested, applied)
            : Text("QuantityUnchanged"));
    }

    private void ApplyPrice(NewListing item, MarketQuoteResult result, int original)
    {
        var decision = PriceCalculator.Calculate((uint)original, (uint)configuration.MinimumUnitPrice, result);
        switch (decision.Kind)
        {
            case PriceDecisionKind.Update when addons.SetAskingPrice(decision.TargetPrice!.Value):
            case PriceDecisionKind.Unchanged:
                var quote = decision.Quote!;
                Print(Format("NewListingFilled", item.Name, decision.TargetPrice!.Value, quote.DataCenter, quote.WorldName));
                break;

            case PriceDecisionKind.BelowMinimum:
                Print(Format("BelowMinimum", configuration.MinimumUnitPrice));
                break;

            case PriceDecisionKind.Unavailable:
                Print(Format("QuoteUnavailable", string.Join("、", decision.UnavailableCenters)));
                break;

            case PriceDecisionKind.NoEligibleCompetitor:
                Print(Text("NoCompetitor"));
                break;

            default:
                Print(Text("DialogChanged"));
                break;
        }
    }

    private bool IsCurrent(NewListing item)
        => player.ContentId == item.CharacterId && dataReader.ActiveRetainerId == item.RetainerId;

    private void Print(string message) => chat.Print($"[profiteer-helper] {message}");
    private string Text(string key) => UiText.Get(configuration.Language, key);
    private string Format(string key, params object[] values) => UiText.Format(configuration.Language, key, values);

    internal void CancelPending()
    {
        openedItem = null;
        windowAddress = 0;
        originalPrice = null;
        originalQuantity = null;
        cancellation?.Cancel();
        cancellation?.Dispose();
        cancellation = null;
        lookup = null;
    }

    public void Dispose()
    {
        contextMenu.OnMenuOpened -= OnMenuOpened;
        lifecycle.UnregisterListener(AddonEvent.PostSetup, SellAddon, OnSellOpened);
        lifecycle.UnregisterListener(AddonEvent.PreFinalize, SellAddon, OnSellClosed);
        CancelPending();
    }

    private sealed record NewListing(ItemQuality Key, string Name, ulong CharacterId, ulong RetainerId,
        int AvailableQuantity);
}
