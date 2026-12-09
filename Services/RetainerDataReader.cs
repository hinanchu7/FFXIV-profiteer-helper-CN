using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using ProfiteerHelper.Models;

namespace ProfiteerHelper.Services;

public sealed unsafe class RetainerDataReader
{
    private readonly IGameGui gameGui;
    private readonly IDataManager dataManager;
    private readonly IPluginLog log;
    private long nextEmptyListingDiagnosticAt;

    public RetainerDataReader(IGameGui gameGui, IDataManager dataManager, IPluginLog log)
    {
        this.gameGui = gameGui;
        this.dataManager = dataManager;
        this.log = log;
    }

    public ulong ActiveRetainerId
    {
        get
        {
            var module = ItemOrderModule.Instance();
            return module == null ? 0 : module->ActiveRetainerId;
        }
    }

    public IReadOnlyList<RetainerInfo> ReadRetainers()
    {
        var result = new List<RetainerInfo>();
        var manager = RetainerManager.Instance();
        if (manager == null || !manager->IsReady)
        {
            return result;
        }

        for (uint index = 0; index < manager->GetRetainerCount(); index++)
        {
            var retainer = manager->GetRetainerBySortedIndex(index);
            if (retainer == null || retainer->RetainerId == 0 || retainer->Name[0] == 0)
            {
                continue;
            }

            result.Add(new RetainerInfo(
                retainer->RetainerId,
                ReadNullTerminatedUtf8(retainer->Name),
                retainer->MarketItemCount,
                retainer->Available));
        }

        return result;
    }

    public RetainerInfo? FindRetainer(ulong retainerId)
        => ReadRetainers().FirstOrDefault(x => x.Id == retainerId);

    public IReadOnlyList<SaleListingSnapshot> ReadCurrentListings()
    {
        var activeRetainerId = ActiveRetainerId;
        if (activeRetainerId == 0)
        {
            return [];
        }

        var sellListPtr = gameGui.GetAddonByName("RetainerSellList", 1);
        if (sellListPtr.IsNull || !sellListPtr.IsReady || !sellListPtr.IsVisible)
        {
            return [];
        }

        var sellList = (AtkUnitBase*)sellListPtr.Address;
        var inventoryManager = InventoryManager.Instance();
        if (sellList == null || inventoryManager == null || sellList->AtkValues == null)
        {
            return [];
        }

        var container = inventoryManager->GetInventoryContainer(InventoryType.RetainerMarket);
        var infoProxy = InfoModule.Instance()->GetInfoProxyItemSearch();
        if (container == null || !container->IsLoaded || container->Items == null)
        {
            return [];
        }

        var listingBySlot = new Dictionary<ushort, MarketBoardListing>();
        if (infoProxy != null)
        {
            var listingCount = Math.Min((int)infoProxy->RetainerListingCount, infoProxy->RetainerListings.Length);
            for (var index = 0; index < listingCount; index++)
            {
                var listing = infoProxy->RetainerListings[index];
                if (listing.ListingId == 0 || listing.RetainerId != activeRetainerId)
                {
                    continue;
                }
                listingBySlot[listing.ContainerIndex] = listing;
            }
        }

        var result = new List<SaleListingSnapshot>();
        var orderedSlotCount = 0;
        var populatedSlotCount = 0;
        for (var visualIndex = 0; visualIndex < 20; visualIndex++)
        {
            var valueIndex = 15 + (visualIndex * 13);
            if (valueIndex >= sellList->AtkValuesCount)
            {
                break;
            }

            var orderValue = sellList->AtkValues[valueIndex];
            if ((byte)orderValue.Type == 0)
            {
                continue;
            }

            var inventorySlot = orderValue.Int;
            if (inventorySlot < 0 || inventorySlot >= container->Size)
            {
                continue;
            }
            orderedSlotCount++;

            var item = container->GetInventorySlot(inventorySlot);
            if (item == null || item->ItemId == 0)
            {
                continue;
            }
            populatedSlotCount++;

            var containerIndex = (ushort)inventorySlot;
            var hasListingMetadata = listingBySlot.TryGetValue(containerIndex, out var listing);
            var isHq = item->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality);

            var marketPrice = inventoryManager->GetRetainerMarketPrice((short)inventorySlot);
            var price = hasListingMetadata && listing.UnitPrice > 0
                ? listing.UnitPrice
                : ClampPrice(marketPrice);
            var listingId = hasListingMetadata
                ? listing.ListingId
                : CreateFallbackListingId(containerIndex, item->ItemId, isHq);

            result.Add(new SaleListingSnapshot(
                listingId,
                activeRetainerId,
                containerIndex,
                visualIndex,
                item->ItemId,
                ResolveItemName(item->ItemId),
                isHq,
                hasListingMetadata && listing.IsMannequin,
                (int)item->Quantity,
                price));
        }

        if (result.Count == 0 && Environment.TickCount64 >= nextEmptyListingDiagnosticAt)
        {
            nextEmptyListingDiagnosticAt = Environment.TickCount64 + 1_000;
            log.Debug(
                "Retainer listing read returned zero: active={ActiveRetainerId}, addonValues={AtkValueCount}, "
                + "containerSize={ContainerSize}, orderedSlots={OrderedSlotCount}, populatedSlots={PopulatedSlotCount}, "
                + "retainerMetadata={MetadataCount}.",
                activeRetainerId,
                sellList->AtkValuesCount,
                container->Size,
                orderedSlotCount,
                populatedSlotCount,
                listingBySlot.Count);
        }

        return result;
    }

    public bool IsListingStillPresent(SaleListingSnapshot listing)
    {
        if (ActiveRetainerId != listing.RetainerId)
        {
            return false;
        }

        var inventoryManager = InventoryManager.Instance();
        if (inventoryManager == null)
        {
            return false;
        }

        var container = inventoryManager->GetInventoryContainer(InventoryType.RetainerMarket);
        if (container == null
           || !container->IsLoaded
           || container->Items == null
           || listing.ContainerIndex >= container->Size)
        {
            return false;
        }

        var item = container->GetInventorySlot(listing.ContainerIndex);
        return item != null
               && item->ItemId == listing.ItemId
               && (int)item->Quantity == listing.Quantity
               && item->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality) == listing.IsHq;
    }

    public uint ReadRetainerMarketPrice(ushort containerIndex)
    {
        var inventory = InventoryManager.Instance();
        return inventory == null ? 0 : ClampPrice(inventory->GetRetainerMarketPrice((short)containerIndex));
    }

    public string ResolveItemName(uint itemId)
    {
        try
        {
            return dataManager.GetExcelSheet<Item>().GetRow(itemId).Name.ExtractText();
        }
        catch (Exception ex)
        {
            log.Verbose(ex, "Could not resolve item name for {ItemId}.", itemId);
            return $"#{itemId}";
        }
    }

    private static string ReadNullTerminatedUtf8(Span<byte> bytes)
    {
        var terminator = bytes.IndexOf((byte)0);
        return System.Text.Encoding.UTF8.GetString(terminator < 0 ? bytes : bytes[..terminator]);
    }

    private static uint ClampPrice(ulong price)
        => price > uint.MaxValue ? uint.MaxValue : (uint)price;

    private static ulong CreateFallbackListingId(ushort containerIndex, uint itemId, bool isHq)
        => 0xF000_0000_0000_0000UL
           | ((ulong)itemId << 17)
           | ((ulong)containerIndex << 1)
           | (isHq ? 1UL : 0UL);
}
