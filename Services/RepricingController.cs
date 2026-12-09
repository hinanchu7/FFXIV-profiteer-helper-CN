using Dalamud.Game.ClientState.Conditions;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Services;
using ProfiteerHelper.Configuration;
using ProfiteerHelper.Integrations;
using ProfiteerHelper.Localization;
using ProfiteerHelper.Models;
using ProfiteerHelper.Pricing;

namespace ProfiteerHelper.Services;

public sealed class RepricingController : IDisposable
{
    private const int UiTimeoutMs = 10_000;
    private const int AcknowledgementTimeoutMs = 15_000;
    private const int BridgeEndTimeoutMs = 35_000;
    private const int HeartbeatIntervalMs = 5_000;
    private const int LocalActionIntervalMs = 250;
    private const int SellListSettleMs = 5_000;
    private const int MaxLogEntries = 500;

    private readonly PluginConfiguration configuration;
    private readonly IPlayerState playerState;
    private readonly IClientState clientState;
    private readonly ICondition condition;
    private readonly UniversalisClient universalis;
    private readonly IPluginLog log;
    private readonly RetainerDataReader dataReader;
    private readonly AddonInteractionService addons;
    private readonly AutoRetainerBridgeClient bridge;
    private readonly MarketbuddyLockClient marketbuddy;
    private readonly ServerActionThrottle serverThrottle = new();

    private RepricingPhase phase = RepricingPhase.Idle;
    private long phaseEnteredAt;
    private long pauseStartedAt;
    private long lastLocalActionAt;
    private long nextHeartbeatAt;
    private uint startingTerritory;
    private ulong startingCharacterId;
    private string jobId = string.Empty;
    private ulong[] selectedRetainerIds = [];
    private ulong currentRetainerId;
    private string currentRetainerName = string.Empty;
    private List<ulong> pendingListingIds = [];
    private int listingIndex;
    private SaleListingSnapshot? currentListing;
    private uint pendingTargetPrice;
    private MarketQuote? currentQuote;
    private nint currentDialog;
    private IReadOnlyList<RetainerInfo> ownedRetainers = [];
    private CancellationTokenSource? lookupCancellation;
    private Task<IReadOnlyDictionary<ItemQuality, MarketQuoteResult>>? lookup;
    private IReadOnlyDictionary<ItemQuality, MarketQuoteResult> quotes = new Dictionary<ItemQuality, MarketQuoteResult>();

    public bool IsPreview { get; private set; }
    private bool pauseRequested;
    private bool cancellationSent;
    private bool cancellationIsUserStop;

    public bool IsRunning { get; private set; }
    public bool IsPaused { get; private set; }
    public bool PausePending => pauseRequested && !IsPaused;
    public bool IsStopping => phase is RepricingPhase.Cancelling or RepricingPhase.WaitingForBridgeEnd;
    public string CurrentRetainerName => currentRetainerName;
    public string CurrentItemName => currentListing?.ItemName ?? string.Empty;
    public int CurrentRetainerNumber => currentRetainerId == 0 ? ProcessedRetainers : Math.Min(TotalRetainers, ProcessedRetainers + 1);
    public int TotalRetainers { get; private set; }
    public int ProcessedRetainers { get; private set; }
    public int CurrentItemNumber => currentListing == null ? Math.Min(listingIndex, TotalItems) : Math.Min(listingIndex + 1, TotalItems);
    public int TotalItems { get; private set; }
    public string LastStatus { get; private set; }
    public RepricingSummary Summary { get; } = new();
    public IReadOnlyList<SessionLogEntry> Entries => entries;
    private readonly List<SessionLogEntry> entries = [];

    internal RepricingController(
        PluginConfiguration configuration,
        IPlayerState playerState,
        IClientState clientState,
        ICondition condition,
        UniversalisClient universalis,
        IPluginLog log,
        RetainerDataReader dataReader,
        AddonInteractionService addons,
        AutoRetainerBridgeClient bridge,
        MarketbuddyLockClient marketbuddy)
    {
        this.configuration = configuration;
        this.playerState = playerState;
        this.clientState = clientState;
        this.condition = condition;
        this.universalis = universalis;
        this.log = log;
        this.dataReader = dataReader;
        this.addons = addons;
        this.bridge = bridge;
        this.marketbuddy = marketbuddy;

        LastStatus = Text("Idle");
        bridge.RetainerReady += OnRetainerReady;
        bridge.JobEnded += OnJobEnded;
    }

    public bool Start(IReadOnlyCollection<ulong> selectedIds, bool preview)
    {
        if (IsRunning)
        {
            return false;
        }

        configuration.Normalize();
        if (!bridge.TryGetProtocolVersion(out var protocolVersion)
           || protocolVersion != AutoRetainerBridgeClient.RequiredProtocolVersion)
        {
            LastStatus = Text("DependencyRequired");
            return false;
        }

        if (!playerState.IsLoaded
           || playerState.ContentId == 0
           || playerState.CurrentWorld.RowId != playerState.HomeWorld.RowId)
        {
            LastStatus = Text("HomeWorldRequired");
            return false;
        }

        if (!condition[ConditionFlag.OccupiedSummoningBell] || !addons.IsReadyVisible("RetainerList"))
        {
            LastStatus = Text("RetainerListRequired");
            return false;
        }

        var retainers = dataReader.ReadRetainers();
        var availableById = retainers.Where(x => x.Available).ToDictionary(x => x.Id);
        var validatedSelection = selectedIds
            .Where(availableById.ContainsKey)
            .Distinct()
            .ToArray();
        if (validatedSelection.Length == 0)
        {
            LastStatus = Text("SelectAtLeastOne");
            return false;
        }

        ResetRunState();
        selectedRetainerIds = validatedSelection;
        ownedRetainers = retainers;
        IsPreview = preview;
        TotalRetainers = selectedRetainerIds.Length;
        startingCharacterId = playerState.ContentId;
        startingTerritory = clientState.TerritoryType;
        jobId = Guid.NewGuid().ToString("N");

        var marketbuddyLocked = marketbuddy.TryAcquire();
        var startResult = bridge.Start(jobId, selectedRetainerIds);
        if (startResult != 0)
        {
            marketbuddy.Release();
            jobId = string.Empty;
            LastStatus = Format("StartRejected", DescribeStartResult(startResult));
            return false;
        }

        IsRunning = true;
        nextHeartbeatAt = Environment.TickCount64 + HeartbeatIntervalMs;
        SetPhase(RepricingPhase.WaitingForRetainerReady);
        LastStatus = Format("JobStarted", TotalRetainers);
        AddGeneralLog(SessionLogLevel.Info, LastStatus);
        if (marketbuddyLocked)
        {
            AddGeneralLog(SessionLogLevel.Info, Text("MarketbuddyLocked"));
        }
        return true;
    }

    public void RequestPause()
    {
        if (!IsRunning || IsPaused || IsStopping)
        {
            return;
        }

        pauseRequested = true;
        LastStatus = Text("Pausing");
    }

    public void Resume()
    {
        if (!IsRunning || !IsPaused || IsStopping)
        {
            return;
        }

        var now = Environment.TickCount64;
        if (pauseStartedAt > 0)
        {
            var pausedFor = now - pauseStartedAt;
            phaseEnteredAt += pausedFor;
        }
        pauseStartedAt = 0;
        IsPaused = false;
        pauseRequested = false;
        LastStatus = Text("Running");
    }

    public void RequestStop()
    {
        if (!IsRunning || IsStopping)
        {
            return;
        }

        cancellationIsUserStop = true;
        LastStatus = Text("Stopping");
        CancelLookup();
        AddGeneralLog(SessionLogLevel.Info, Text("Stopped"));
        IsPaused = false;
        pauseRequested = false;
        SetPhase(RepricingPhase.Cancelling);
    }

    public void ClearLog()
        => entries.Clear();

    public void HandleUnhandledException(Exception exception)
    {
        log.Error(exception, "Unhandled exception in repricing state machine.");
        BeginAbort(
            configuration.Language == UiLanguage.Chinese
                ? "调价状态机发生未处理异常，正在安全停止。"
                : "The repricing state machine encountered an unhandled error and is stopping safely.");
    }

    public void Tick()
    {
        if (!IsRunning)
        {
            return;
        }

        SendHeartbeatIfDue();
        if (!IsRunning)
        {
            return;
        }

        if (phase is not RepricingPhase.Cancelling and not RepricingPhase.WaitingForBridgeEnd
           && !ValidateEnvironment())
        {
            BeginAbort(Text("EnvironmentChanged"));
        }

        if (phase == RepricingPhase.Cancelling)
        {
            TickCancellation();
            return;
        }

        if (phase == RepricingPhase.WaitingForBridgeEnd)
        {
            if (PhaseTimedOut(BridgeEndTimeoutMs))
            {
                FinishLocal(100);
            }
            return;
        }

        if (pauseRequested && CanPauseAtCurrentPhase())
        {
            pauseRequested = false;
            IsPaused = true;
            pauseStartedAt = Environment.TickCount64;
            LastStatus = Text("Paused");
        }

        if (IsPaused)
        {
            return;
        }

        try
        {
            TickPhase();
        }
        catch (Exception ex)
        {
            log.Error(ex, "Unhandled repricing state-machine error.");
            BeginAbort(ex.Message);
        }
    }

    private void TickPhase()
    {
        switch (phase)
        {
            case RepricingPhase.WaitingForRetainerReady:
                break;

            case RepricingPhase.WaitingForRetainerMenu:
                TickWaitingForRetainerMenu();
                break;

            case RepricingPhase.WaitingForSellList:
                TickWaitingForSellList();
                break;

            case RepricingPhase.PreparingItem:
                TickPreparingItem();
                break;

            case RepricingPhase.WaitingForContextMenu:
                TickWaitingForContextMenu();
                break;

            case RepricingPhase.WaitingForSellDialog:
                TickWaitingForSellDialog();
                break;

            case RepricingPhase.WaitingForQuotes:
                TickWaitingForQuotes();
                break;

            case RepricingPhase.WaitingForConfirmThrottle:
                TickWaitingForConfirmThrottle();
                break;

            case RepricingPhase.WaitingForAcknowledgement:
                TickWaitingForAcknowledgement();
                break;

            case RepricingPhase.WaitingForSellListAfterItem:
                TickWaitingForSellListAfterItem();
                break;

            case RepricingPhase.ClosingRetainerSellList:
                TickClosingRetainerSellList();
                break;

            case RepricingPhase.WaitingForRetainerMenuAfterClose:
                TickWaitingForRetainerMenuAfterClose();
                break;

            case RepricingPhase.CompletingRetainer:
                TickCompletingRetainer();
                break;
        }
    }

    private void TickWaitingForRetainerMenu()
    {
        if (PhaseTimedOut(UiTimeoutMs))
        {
            BeginAbort(Text("UiTimeout"));
            return;
        }

        if (dataReader.ActiveRetainerId != currentRetainerId)
        {
            return;
        }

        if (addons.IsReadyVisible("SelectString") && CanUseLocalUi())
        {
            if (addons.SelectViewItemsForSale())
            {
                MarkLocalUi();
                SetPhase(RepricingPhase.WaitingForSellList);
            }
            return;
        }

        if (addons.IsReadyVisible("Talk") && CanUseLocalUi())
        {
            if (addons.AdvanceTalk())
            {
                MarkLocalUi();
            }
            return;
        }
    }

    private void TickWaitingForSellList()
    {
        if (!addons.IsReadyVisible("RetainerSellList"))
        {
            if (PhaseTimedOut(UiTimeoutMs))
            {
                BeginAbort(Text("UiTimeout"));
            }
            return;
        }

        var expectedCount = dataReader.FindRetainer(currentRetainerId)?.MarketItemCount ?? 0;
        var listings = dataReader.ReadCurrentListings();
        var settled = PhaseElapsedMs() >= SellListSettleMs;
        if (settled && listings.Count < expectedCount)
        {
            AddGeneralLog(SessionLogLevel.Error, Format("PartialListings", listings.Count, expectedCount));
        }

        if (listings.Count == 0 && settled)
        {
            if (expectedCount == 0)
                AddGeneralLog(SessionLogLevel.Info, Text("NoListings"));
            pendingListingIds = [];
            TotalItems = 0;
            SetPhase(RepricingPhase.ClosingRetainerSellList);
            return;
        }

        if (listings.Count > 0 && (listings.Count >= expectedCount || settled))
        {
            pendingListingIds = listings.Select(x => x.ListingId).Distinct().ToList();
            listingIndex = 0;
            TotalItems = pendingListingIds.Count;
            var requested = listings.Where(listing => !listing.IsMannequin).Select(Key).ToArray();
            lookupCancellation = new CancellationTokenSource();
            lookup = universalis.QueryAsync(requested, playerState.HomeWorld.RowId, ownedRetainers,
                lookupCancellation.Token);
            SetPhase(RepricingPhase.WaitingForQuotes);
            return;
        }

        if (PhaseTimedOut(UiTimeoutMs))
        {
            BeginAbort(Text("UiTimeout"));
        }
    }

    private void TickWaitingForQuotes()
    {
        if (lookup == null || !lookup.IsCompleted)
            return;

        if (lookup.IsCompletedSuccessfully)
        {
            quotes = lookup.Result;
        }
        else
        {
            log.Warning(lookup.Exception, "Universalis lookup failed.");
            quotes = new Dictionary<ItemQuality, MarketQuoteResult>();
        }
        CancelLookup();
        SetPhase(RepricingPhase.PreparingItem);
    }

    private static ItemQuality Key(SaleListingSnapshot listing) => new(listing.ItemId, listing.IsHq);

    private void TickPreparingItem()
    {
        if (listingIndex >= pendingListingIds.Count)
        {
            currentListing = null;
            SetPhase(RepricingPhase.ClosingRetainerSellList);
            return;
        }

        var listingId = pendingListingIds[listingIndex];
        currentQuote = null;
        var refreshed = dataReader.ReadCurrentListings();
        var listing = refreshed.FirstOrDefault(x => x.ListingId == listingId);
        if (listing == null)
        {
            AddItemLog(
                SessionLogLevel.Skipped,
                null,
                null,
                null,
                Text("ListingGone"),
                itemNameOverride: $"Listing {listingId}");
            listingIndex++;
            return;
        }

        currentListing = listing;
        if (listing.IsMannequin)
        {
            AddItemLog(SessionLogLevel.Skipped, listing.CurrentPrice, null, listing.CurrentPrice, Text("Mannequin"));
            listingIndex++;
            currentListing = null;
            return;
        }

        var decision = GetDecision(listing);
        currentQuote = decision.Quote;
        if (IsPreview || decision.Kind is not PriceDecisionKind.Update)
        {
            RecordDecision(listing, decision);
            listingIndex++;
            currentListing = null;
            return;
        }

        if (!CanUseLocalUi())
        {
            return;
        }

        if (addons.OpenListing(listing.VisualIndex))
        {
            MarkLocalUi();
            SetPhase(RepricingPhase.WaitingForContextMenu);
            return;
        }

        if (PhaseTimedOut(UiTimeoutMs))
        {
            FailCurrentItem(Text("UiTimeout"));
        }
    }

    private void TickWaitingForContextMenu()
    {
        if (PhaseTimedOut(UiTimeoutMs))
        {
            FailCurrentItem(Text("UiTimeout"));
            return;
        }

        if (addons.IsReadyVisible("ContextMenu") && CanUseLocalUi())
        {
            switch (addons.SelectAdjustPrice())
            {
                case AdjustPriceActionState.Available:
                    MarkLocalUi();
                    SetPhase(RepricingPhase.WaitingForSellDialog);
                    break;

                case AdjustPriceActionState.Unavailable:
                    log.Debug(
                        "Listing {ListingId} has no Adjust Price context-menu action; skipping as non-repriceable.",
                        currentListing?.ListingId ?? 0UL);
                    MarkLocalUi();
                    SkipCurrentItem(Text("NonRepriceable"));
                    break;
            }
            return;
        }
    }

    private void TickWaitingForSellDialog()
    {
        var listing = currentListing;
        if (listing != null && addons.TryReadSellDialog(out var dialog))
        {
            if (!dataReader.IsListingStillPresent(listing) || !dialog.Matches(listing.ItemName, listing.IsHq))
            {
                SkipCurrentItem(Text("ListingGone"));
                return;
            }

            listing = listing with { CurrentPrice = (uint)dialog.UnitPrice };
            currentListing = listing;
            var decision = GetDecision(listing);
            currentQuote = decision.Quote;
            if (decision.Kind != PriceDecisionKind.Update)
            {
                RecordDecision(listing, decision);
                addons.CancelSellDialog();
                SetPhase(RepricingPhase.WaitingForSellListAfterItem);
                return;
            }

            currentDialog = dialog.Address;
            pendingTargetPrice = decision.TargetPrice!.Value;
            SetPhase(RepricingPhase.WaitingForConfirmThrottle);
            return;
        }

        if (PhaseTimedOut(UiTimeoutMs))
            FailCurrentItem(Text("UiTimeout"));
    }

    private PriceDecision GetDecision(SaleListingSnapshot listing)
        => PriceCalculator.Calculate(listing.CurrentPrice, (uint)configuration.MinimumUnitPrice,
            quotes.GetValueOrDefault(Key(listing), MarketQuoteResult.Unavailable));

    private void RecordDecision(SaleListingSnapshot listing, PriceDecision decision)
    {
        switch (decision.Kind)
        {
            case PriceDecisionKind.Unavailable:
                AddItemLog(SessionLogLevel.Error, listing.CurrentPrice, decision.Quote?.UnitPrice,
                    null, Format("QuoteUnavailable", string.Join("、", decision.UnavailableCenters)));
                break;

            case PriceDecisionKind.NoEligibleCompetitor:
                AddItemLog(SessionLogLevel.Skipped, listing.CurrentPrice, null, null, Text("NoCompetitor"));
                break;

            case PriceDecisionKind.BelowMinimum:
                AddItemLog(SessionLogLevel.Skipped, listing.CurrentPrice, decision.Quote?.UnitPrice,
                    decision.TargetPrice, Format("BelowMinimum", configuration.MinimumUnitPrice));
                break;

            case PriceDecisionKind.Unchanged:
                Summary.CountUnchanged();
                AddItemLog(SessionLogLevel.Info, listing.CurrentPrice, decision.Quote?.UnitPrice,
                    decision.TargetPrice, Text("Unchanged"), countSummary: false);
                break;

            case PriceDecisionKind.Update when IsPreview:
                AddItemLog(SessionLogLevel.Preview, listing.CurrentPrice, decision.Quote?.UnitPrice,
                    decision.TargetPrice, Text("Previewed"));
                break;
        }
    }

    private void TickWaitingForConfirmThrottle()
    {
        if (!serverThrottle.CanAct())
        {
            return;
        }

        var listing = currentListing;
        if (listing == null || !dataReader.IsListingStillPresent(listing))
        {
            SkipCurrentItem(Text("ListingGone"));
            return;
        }

        if (!addons.TryReadSellDialog(out var dialog) || dialog.Address != currentDialog ||
            !dialog.Matches(listing.ItemName, listing.IsHq) || dialog.UnitPrice != (int)listing.CurrentPrice)
        {
            FailCurrentItem(Text("DialogChanged"));
            return;
        }

        if (addons.SetAskingPrice(pendingTargetPrice) && addons.ConfirmAskingPrice())
        {
            serverThrottle.Mark();
            SetPhase(RepricingPhase.WaitingForAcknowledgement);
            return;
        }

        FailCurrentItem(Text("UiTimeout"));
    }

    private void TickWaitingForAcknowledgement()
    {
        if (currentListing == null)
        {
            BeginAbort(Text("UiTimeout"));
            return;
        }

        var dialogClosed = !addons.IsReadyVisible("RetainerSell");
        var sellListReady = addons.IsReadyVisible("RetainerSellList");
        var acknowledgedPrice = dataReader.ReadRetainerMarketPrice(currentListing.ContainerIndex);
        if (dialogClosed && sellListReady && acknowledgedPrice == pendingTargetPrice)
        {
            var message = Format(
                "Updated",
                currentListing.CurrentPrice,
                pendingTargetPrice,
                currentQuote?.UnitPrice ?? 0);
            AddItemLog(
                SessionLogLevel.Success,
                currentListing.CurrentPrice,
                currentQuote?.UnitPrice,
                pendingTargetPrice,
                message);
            listingIndex++;
            currentListing = null;
            pendingTargetPrice = 0;
            currentQuote = null;
            SetPhase(RepricingPhase.PreparingItem);
            return;
        }

        if (PhaseTimedOut(AcknowledgementTimeoutMs))
        {
            FailCurrentItem(Text("AckTimeout"));
        }
    }

    private void TickWaitingForSellListAfterItem()
    {
        if (PhaseTimedOut(UiTimeoutMs))
        {
            BeginAbort(Text("UiTimeout"));
            return;
        }

        if (addons.IsReadyVisible("ContextMenu"))
        {
            addons.CloseContextMenu();
            return;
        }

        if (addons.IsReadyVisible("RetainerSell"))
        {
            addons.CancelSellDialog();
            return;
        }

        if (addons.IsReadyVisible("RetainerSellList"))
        {
            listingIndex++;
            currentListing = null;
            pendingTargetPrice = 0;
            currentQuote = null;
            SetPhase(RepricingPhase.PreparingItem);
            return;
        }
    }

    private void TickClosingRetainerSellList()
    {
        if (PhaseTimedOut(UiTimeoutMs))
        {
            BeginAbort(Text("UiTimeout"));
            return;
        }

        if (addons.IsReadyVisible("RetainerSellList"))
        {
            if (CanUseLocalUi() && addons.CloseRetainerSellList())
            {
                MarkLocalUi();
                SetPhase(RepricingPhase.WaitingForRetainerMenuAfterClose);
            }
            return;
        }

        if (addons.IsReadyVisible("SelectString"))
        {
            SetPhase(RepricingPhase.CompletingRetainer);
            return;
        }
    }

    private void TickWaitingForRetainerMenuAfterClose()
    {
        if (addons.IsReadyVisible("SelectString"))
        {
            SetPhase(RepricingPhase.CompletingRetainer);
            return;
        }

        if (PhaseTimedOut(UiTimeoutMs))
        {
            BeginAbort(Text("UiTimeout"));
        }
    }

    private void TickCompletingRetainer()
    {
        if (currentRetainerId == 0 || !bridge.Complete(jobId, currentRetainerId))
        {
            BeginAbort(Text("DependencyLost"));
            return;
        }

        ProcessedRetainers++;
        currentRetainerId = 0;
        pendingListingIds = [];
        listingIndex = 0;
        TotalItems = 0;
        currentListing = null;
        SetPhase(RepricingPhase.WaitingForRetainerReady);
    }

    private void TickCancellation()
    {
        if (!cancellationSent)
        {
            if (addons.CleanupToRetainerMenu() || PhaseTimedOut(UiTimeoutMs))
            {
                cancellationSent = true;
                bridge.Cancel(jobId);
                SetPhase(RepricingPhase.WaitingForBridgeEnd);
            }
        }
    }

    private void FailCurrentItem(string message)
    {
        AddItemLog(
            SessionLogLevel.Error,
            currentListing?.CurrentPrice,
            currentQuote?.UnitPrice,
            pendingTargetPrice == 0 ? null : pendingTargetPrice,
            message);
        addons.CloseContextMenu();
        addons.CancelSellDialog();
        SetPhase(RepricingPhase.WaitingForSellListAfterItem);
    }

    private void SkipCurrentItem(string message)
    {
        AddItemLog(
            SessionLogLevel.Skipped,
            currentListing?.CurrentPrice,
            null,
            currentListing?.CurrentPrice,
            message);
        addons.CloseContextMenu();
        addons.CancelSellDialog();
        SetPhase(RepricingPhase.WaitingForSellListAfterItem);
    }

    private void BeginAbort(string message)
    {
        if (!IsRunning || phase is RepricingPhase.Cancelling or RepricingPhase.WaitingForBridgeEnd)
        {
            return;
        }

        LastStatus = message;
        CancelLookup();
        AddGeneralLog(SessionLogLevel.Error, message);
        IsPaused = false;
        pauseRequested = false;
        cancellationIsUserStop = false;
        SetPhase(RepricingPhase.Cancelling);
    }

    private void SendHeartbeatIfDue()
    {
        var now = Environment.TickCount64;
        if (now < nextHeartbeatAt || string.IsNullOrEmpty(jobId))
        {
            return;
        }

        nextHeartbeatAt = now + HeartbeatIntervalMs;
        if (!bridge.TryGetProtocolVersion(out var protocolVersion)
           || protocolVersion != AutoRetainerBridgeClient.RequiredProtocolVersion
           || !bridge.SendHeartbeat(jobId, currentRetainerId))
        {
            BeginAbort(Text("DependencyLost"));
        }
    }

    private bool ValidateEnvironment()
    {
        return playerState.IsLoaded
               && playerState.ContentId == startingCharacterId
               && playerState.CurrentWorld.RowId == playerState.HomeWorld.RowId
               && clientState.TerritoryType == startingTerritory
               && condition[ConditionFlag.OccupiedSummoningBell];
    }

    private bool CanPauseAtCurrentPhase()
    {
        return phase is RepricingPhase.WaitingForRetainerReady
            or RepricingPhase.WaitingForRetainerMenu
            or RepricingPhase.WaitingForSellList
            or RepricingPhase.PreparingItem
            or RepricingPhase.WaitingForQuotes
            or RepricingPhase.WaitingForConfirmThrottle
            or RepricingPhase.ClosingRetainerSellList;
    }

    private void OnRetainerReady(string clientId, string eventJobId, ulong retainerId, string retainerName)
    {
        if (!IsRunning
           || clientId != AutoRetainerBridgeClient.ClientId
           || eventJobId != jobId
           || !selectedRetainerIds.Contains(retainerId))
        {
            return;
        }

        currentRetainerId = retainerId;
        currentRetainerName = retainerName;
        pendingListingIds = [];
        listingIndex = 0;
        TotalItems = 0;
        currentListing = null;
        currentQuote = null;
        LastStatus = Format("RetainerReady", retainerName);
        AddGeneralLog(SessionLogLevel.Info, LastStatus);
        if (phase is not RepricingPhase.Cancelling and not RepricingPhase.WaitingForBridgeEnd)
        {
            SetPhase(RepricingPhase.WaitingForRetainerMenu);
        }
    }

    private void OnJobEnded(string clientId, string eventJobId, int resultCode)
    {
        if (!IsRunning
           || clientId != AutoRetainerBridgeClient.ClientId
           || eventJobId != jobId)
        {
            return;
        }

        FinishLocal(resultCode);
    }

    private void FinishLocal(int resultCode)
    {
        CancelLookup();
        var wasUserStop = cancellationIsUserStop;
        var wasLocalCancellation = phase is RepricingPhase.Cancelling or RepricingPhase.WaitingForBridgeEnd;
        IsRunning = false;
        IsPaused = false;
        pauseRequested = false;
        cancellationSent = false;
        cancellationIsUserStop = false;
        pauseStartedAt = 0;
        phase = RepricingPhase.Idle;
        var marketbuddyWasLocked = marketbuddy.Acquired;
        marketbuddy.Release();
        if (marketbuddyWasLocked)
        {
            AddGeneralLog(SessionLogLevel.Info, Text("MarketbuddyUnlocked"));
        }

        if (wasUserStop)
        {
            LastStatus = Text("Stopped");
        }
        else if (resultCode == 0)
        {
            LastStatus = Format("JobFinished", Text("Completed"));
            AddGeneralLog(SessionLogLevel.Success, LastStatus);
        }
        else if (resultCode != 100 || !wasLocalCancellation)
        {
            LastStatus = Format("UnexpectedEnd", resultCode, DescribeEndResult(resultCode));
            AddGeneralLog(SessionLogLevel.Error, LastStatus);
        }

        jobId = string.Empty;
        currentRetainerId = 0;
        currentListing = null;
        pendingListingIds = [];
    }

    private void ResetRunState()
    {
        entries.Clear();
        Summary.Reset();
        ProcessedRetainers = 0;
        TotalRetainers = 0;
        TotalItems = 0;
        listingIndex = 0;
        selectedRetainerIds = [];
        ownedRetainers = [];
        quotes = new Dictionary<ItemQuality, MarketQuoteResult>();
        currentRetainerId = 0;
        currentRetainerName = string.Empty;
        currentListing = null;
        pendingTargetPrice = 0;
        currentQuote = null;
        pendingListingIds = [];
        pauseRequested = false;
        IsPaused = false;
        pauseStartedAt = 0;
        cancellationSent = false;
        cancellationIsUserStop = false;
    }

    private void SetPhase(RepricingPhase nextPhase)
    {
        phase = nextPhase;
        phaseEnteredAt = Environment.TickCount64;
        pauseStartedAt = IsPaused ? phaseEnteredAt : 0;
    }

    private long PhaseElapsedMs()
        => Environment.TickCount64 - phaseEnteredAt;

    private bool PhaseTimedOut(int timeoutMs)
        => PhaseElapsedMs() >= timeoutMs;

    private bool CanUseLocalUi()
        => Environment.TickCount64 - lastLocalActionAt >= LocalActionIntervalMs;

    private void MarkLocalUi()
        => lastLocalActionAt = Environment.TickCount64;

    private void AddItemLog(
        SessionLogLevel level,
        uint? oldPrice,
        uint? competitorPrice,
        uint? targetPrice,
        string message,
        bool countSummary = true,
        string? itemNameOverride = null)
    {
        entries.Add(new SessionLogEntry(
            DateTimeOffset.Now,
            level,
            currentRetainerName,
            itemNameOverride ?? currentListing?.ItemName ?? string.Empty,
            currentListing?.IsHq ?? false,
            oldPrice,
            competitorPrice,
            targetPrice,
            message,
            currentQuote));

        TrimLog();
        if (countSummary)
        {
            Summary.Count(level);
        }
    }

    private void AddGeneralLog(SessionLogLevel level, string message)
    {
        entries.Add(new SessionLogEntry(
            DateTimeOffset.Now,
            level,
            currentRetainerName,
            string.Empty,
            false,
            null,
            null,
            null,
            message));
        TrimLog();
    }

    private void TrimLog()
    {
        if (entries.Count > MaxLogEntries)
        {
            entries.RemoveRange(0, entries.Count - MaxLogEntries);
        }
    }

    private string DescribeStartResult(int resultCode)
    {
        return resultCode switch
        {
            1 => configuration.Language == UiLanguage.Chinese ? "AutoRetainer-CN 正忙" : "AutoRetainer-CN is busy",
            2 => Text("RetainerListRequired"),
            3 => Text("SelectAtLeastOne"),
            4 => Text("HomeWorldRequired"),
            5 => Text("InternalError"),
            -1 => Text("DependencyLost"),
            _ => resultCode.ToString(CultureInfo.InvariantCulture),
        };
    }

    private string DescribeEndResult(int resultCode)
    {
        return resultCode switch
        {
            100 => Text("Cancelled"),
            101 => Text("HeartbeatTimeout"),
            102 => Text("EnvironmentChanged"),
            103 => Text("UiTimeout"),
            104 => Text("DependencyLost"),
            105 => Text("InternalError"),
            _ => Text("Error"),
        };
    }

    private string Text(string key)
        => UiText.Get(configuration.Language, key);

    private string Format(string key, params object[] args)
        => UiText.Format(configuration.Language, key, args);

    private void CancelLookup()
    {
        lookupCancellation?.Cancel();
        lookupCancellation?.Dispose();
        lookupCancellation = null;
        lookup = null;
    }

    public void Dispose()
    {
        CancelLookup();
        bridge.RetainerReady -= OnRetainerReady;
        bridge.JobEnded -= OnJobEnded;

        if (IsRunning && !string.IsNullOrEmpty(jobId))
        {
            addons.CleanupToRetainerMenu();
            bridge.Cancel(jobId);
        }
        marketbuddy.Release();
    }

    private enum RepricingPhase
    {
        Idle,
        WaitingForRetainerReady,
        WaitingForRetainerMenu,
        WaitingForSellList,
        PreparingItem,
        WaitingForContextMenu,
        WaitingForSellDialog,
        WaitingForQuotes,
        WaitingForConfirmThrottle,
        WaitingForAcknowledgement,
        WaitingForSellListAfterItem,
        ClosingRetainerSellList,
        WaitingForRetainerMenuAfterClose,
        CompletingRetainer,
        Cancelling,
        WaitingForBridgeEnd,
    }
}
