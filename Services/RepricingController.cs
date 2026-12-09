using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using ProfiteerHelper.Configuration;
using ProfiteerHelper.Integrations;
using ProfiteerHelper.Models;
using ProfiteerHelper.Pricing;

namespace ProfiteerHelper.Services;

internal sealed class RepricingController : IDisposable
{
    private const int UiTimeoutMs = 10_000;
    private const int AcknowledgementTimeoutMs = 15_000;

    private readonly PluginConfiguration configuration;
    private readonly IPlayerState player;
    private readonly IClientState clientState;
    private readonly ICondition condition;
    private readonly UniversalisClient universalis;
    private readonly IPluginLog log;
    private readonly RetainerDataReader reader;
    private readonly AddonInteractionService addons;
    private readonly MarketbuddyLockClient marketbuddy;
    private readonly ServerActionThrottle throttle = new();

    private SaleSession? session;
    private Phase phase;
    private long startedAt;
    private CancellationTokenSource? requestCancellation;
    private Task<IReadOnlyDictionary<ItemQuality, MarketQuoteResult>>? request;
    private ListingPriceRow[] targets = [];
    private int targetIndex;
    private uint targetPrice;
    private bool previewOnly;
    private bool stopRequested;

    public bool IsRunning => phase != Phase.Idle;
    public bool CanStop => IsRunning && !stopRequested;
    public bool CanStart => !IsRunning && session != null && SellListIsAvailable();
    public IReadOnlyList<ListingPriceRow> Rows { get; private set; } = [];
    public string? Notice { get; private set; }

    public RepricingController(PluginConfiguration configuration, IPlayerState player,
        IClientState clientState, ICondition condition, UniversalisClient universalis,
        IPluginLog log, RetainerDataReader reader, AddonInteractionService addons,
        MarketbuddyLockClient marketbuddy)
    {
        this.configuration = configuration;
        this.player = player;
        this.clientState = clientState;
        this.condition = condition;
        this.universalis = universalis;
        this.log = log;
        this.reader = reader;
        this.addons = addons;
        this.marketbuddy = marketbuddy;
    }

    public void Start(bool preview, ListingPriceRow? selected = null)
    {
        RefreshSession();
        if (!CanStart || session is not { } activeSession)
            return;

        configuration.Normalize();
        var retainers = reader.ReadRetainers();
        var owner = retainers.FirstOrDefault(retainer => retainer.Id == activeSession.RetainerId);
        if (owner == null)
        {
            Notice = "OwnRetainersUnavailable";
            return;
        }

        var listings = reader.ReadCurrentListings();
        if (selected == null)
        {
            var rows = listings.Select(listing => new ListingPriceRow(listing)).ToArray();
            Rows = rows;
            if (rows.Length == 0)
            {
                Notice = owner.MarketItemCount > 0 ? "ListingsLoading" : "NoListings";
                return;
            }
            targets = rows;
        }
        else
        {
            var current = listings.FirstOrDefault(selected.Listing.MatchesListing);
            if (!Rows.Contains(selected) || current == null)
            {
                selected.Note = "ListingGone";
                return;
            }
            selected.Listing = current;
            selected.Note = null;
            targets = [selected];
        }

        previewOnly = preview;
        targetIndex = 0;
        requestCancellation = new CancellationTokenSource();
        request = universalis.QueryAsync(
            targets.Where(row => !row.Listing.IsMannequin).Select(row => ItemKey(row.Listing)).ToArray(),
            player.HomeWorld.RowId, retainers, requestCancellation.Token);
        Notice = "Fetching";
        SetPhase(Phase.Fetching);
    }

    public void Tick()
    {
        RefreshSession();
        if (!IsRunning)
            return;

        switch (phase)
        {
            case Phase.Fetching:
                TickFetching();
                break;
            case Phase.NextListing:
                TickNextListing();
                break;
            case Phase.ContextMenu:
                TickContextMenu();
                break;
            case Phase.PriceDialog:
                TickPriceDialog();
                break;
            case Phase.Acknowledgement:
                TickAcknowledgement();
                break;
        }
    }

    private void TickFetching()
    {
        if (request is not { IsCompleted: true } completed)
            return;

        var prices = completed.IsCompletedSuccessfully ? completed.Result : null;
        if (completed.Exception is { } exception)
            log.Warning(exception, "Universalis lookup failed.");

        foreach (var row in targets)
        {
            if (!row.Listing.IsMannequin)
                row.Market = prices?.GetValueOrDefault(ItemKey(row.Listing)) ?? MarketQuoteResult.Unavailable;
        }

        ReleaseRequest();
        if (previewOnly)
        {
            Finish();
            return;
        }

        marketbuddy.TryAcquire();
        Notice = "Applying";
        SetPhase(Phase.NextListing);
    }

    private void TickNextListing()
    {
        if (targetIndex == targets.Length)
        {
            Finish();
            return;
        }

        var row = targets[targetIndex];
        if (row.Listing.IsMannequin || row.Market == null)
        {
            Advance();
            return;
        }

        if (!SellListIsAvailable())
        {
            if (HasTimedOut(UiTimeoutMs))
                Abort("DialogChanged");
            return;
        }

        if (!throttle.CanAct())
            return;

        var current = reader.ReadCurrentListings().FirstOrDefault(row.Listing.MatchesListing);
        if (current == null)
        {
            row.Note = "ListingGone";
            Advance();
            return;
        }
        row.Listing = current;
        if (current.CurrentPrice == 0)
        {
            row.Note = "ListingsLoading";
            Advance();
            return;
        }
        var decision = PriceCalculator.Calculate(current.CurrentPrice, (uint)configuration.MinimumUnitPrice, row.Market);
        if (decision.Kind != PriceDecisionKind.Update)
        {
            Advance();
            return;
        }

        if (addons.OpenListing(current.VisualIndex))
        {
            targetPrice = decision.TargetPrice!.Value;
            SetPhase(Phase.ContextMenu);
        }
        else if (HasTimedOut(UiTimeoutMs))
        {
            Abort("UiTimeout");
        }
    }

    private void TickContextMenu()
    {
        if (HasTimedOut(UiTimeoutMs))
        {
            Abort("UiTimeout");
            return;
        }

        switch (addons.SelectAdjustPrice())
        {
            case AdjustPriceActionState.Available:
                SetPhase(Phase.PriceDialog);
                break;
            case AdjustPriceActionState.Unavailable:
                targets[targetIndex].Note = "NonRepriceable";
                addons.CloseContextMenu();
                Advance();
                break;
        }
    }

    private void TickPriceDialog()
    {
        if (!addons.TryReadSellDialog(out var dialog))
        {
            if (HasTimedOut(UiTimeoutMs))
                Abort("UiTimeout");
            return;
        }

        var listing = targets[targetIndex].Listing;
        if (!dialog.Matches(listing.ItemName, listing.IsHq) ||
            dialog.UnitPrice != (int)listing.CurrentPrice || !reader.IsListingStillPresent(listing))
        {
            Abort("DialogChanged");
            return;
        }

        if (!addons.SetAskingPrice(targetPrice) || !addons.ConfirmAskingPrice())
        {
            addons.CancelSellDialog();
            Abort("UiTimeout");
            return;
        }

        throttle.Mark();
        SetPhase(Phase.Acknowledgement);
    }

    private void TickAcknowledgement()
    {
        var row = targets[targetIndex];
        if (SellListIsAvailable() && reader.ReadRetainerMarketPrice(row.Listing.ContainerIndex) == targetPrice)
        {
            // A confirmed repricing can give the existing stack a new market listing ID.
            var updated = reader.ReadCurrentListings().FirstOrDefault(row.Listing.MatchesItemAtSlot);
            if (updated != null && updated.CurrentPrice == targetPrice)
            {
                row.Listing = updated;
                row.Note = "Updated";
                if (stopRequested)
                    Finish();
                else
                    Advance();
                return;
            }
        }

        if (HasTimedOut(AcknowledgementTimeoutMs))
            Abort("AckTimeout");
    }

    public void Stop()
    {
        RefreshSession();
        if (!IsRunning)
            return;

        switch (phase)
        {
            case Phase.Acknowledgement:
                stopRequested = true;
                return;
            case Phase.ContextMenu:
                addons.CloseContextMenu();
                break;
            case Phase.PriceDialog:
                var listing = targets[targetIndex].Listing;
                if (addons.TryReadSellDialog(out var dialog) && dialog.Matches(listing.ItemName, listing.IsHq))
                    addons.CancelSellDialog();
                break;
        }

        Finish();
    }

    public void HandleUnhandledException(Exception exception)
    {
        log.Error(exception, "Unable to process the current retainer listing.");
        Abort("InternalError");
    }

    private void RefreshSession()
    {
        SaleSession? current = null;
        if (player.IsLoaded && player.ContentId != 0 && condition[ConditionFlag.OccupiedSummoningBell] &&
            player.CurrentWorld.RowId == player.HomeWorld.RowId)
        {
            var retainerId = reader.ActiveRetainerId;
            var window = addons.GetAddonAddress(AddonInteractionService.SellList);
            var inNativeAction = phase is Phase.ContextMenu or Phase.PriceDialog or Phase.Acknowledgement;
            if (retainerId != 0 && window != 0 &&
                (inNativeAction || addons.IsReadyVisible(AddonInteractionService.SellList)))
            {
                current = new SaleSession(player.ContentId, retainerId, clientState.TerritoryType, window);
            }
        }

        if (current == session)
            return;

        Finish();
        Rows = [];
        session = current;
    }

    private bool SellListIsAvailable()
        => addons.IsReadyVisible(AddonInteractionService.SellList) &&
           !addons.IsReadyVisible(AddonInteractionService.ListingMenu) &&
           !addons.IsReadyVisible(AddonInteractionService.SellDialog);

    private void Advance()
    {
        targetIndex++;
        SetPhase(Phase.NextListing);
    }

    private void SetPhase(Phase newPhase)
    {
        phase = newPhase;
        startedAt = Environment.TickCount64;
    }

    private bool HasTimedOut(int timeoutMs) => Environment.TickCount64 - startedAt >= timeoutMs;

    private void Abort(string message)
    {
        if (targetIndex < targets.Length && phase is not Phase.Fetching)
            targets[targetIndex].Note = message;
        Finish(message);
    }

    private void Finish(string? notice = null)
    {
        ReleaseRequest();
        marketbuddy.Release();
        targets = [];
        targetIndex = 0;
        stopRequested = false;
        phase = Phase.Idle;
        Notice = notice;
    }

    private void ReleaseRequest()
    {
        requestCancellation?.Cancel();
        requestCancellation?.Dispose();
        requestCancellation = null;
        request = null;
    }

    public void Dispose()
    {
        Stop();
        Finish();
    }

    private static ItemQuality ItemKey(SaleListingSnapshot listing) => new(listing.ItemId, listing.IsHq);

    private readonly record struct SaleSession(ulong CharacterId, ulong RetainerId, uint Territory, nint Window);

    private enum Phase
    {
        Idle,
        Fetching,
        NextListing,
        ContextMenu,
        PriceDialog,
        Acknowledgement,
    }
}

internal sealed class ListingPriceRow(SaleListingSnapshot listing)
{
    public SaleListingSnapshot Listing { get; set; } = listing;
    public MarketQuoteResult? Market { get; set; }
    public string? Note { get; set; }
}
