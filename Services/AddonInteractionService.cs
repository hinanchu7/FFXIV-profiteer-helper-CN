using Dalamud.Memory;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using ProfiteerHelper.Models;

namespace ProfiteerHelper.Services;

public sealed unsafe class AddonInteractionService
{
    internal const string SellList = "RetainerSellList";
    internal const string SellDialog = "RetainerSell";
    internal const string ListingMenu = "ContextMenu";
    private const uint AdjustPriceAddonRowId = 6948;
    private const int ContextMenuEntryOffset = 8;

    private readonly IGameGui gameGui;
    private readonly IDataManager dataManager;
    private readonly IPluginLog log;

    public AddonInteractionService(IGameGui gameGui, IDataManager dataManager, IPluginLog log)
    {
        this.gameGui = gameGui;
        this.dataManager = dataManager;
        this.log = log;
    }

    public bool IsReadyVisible(string addonName)
    {
        var addon = gameGui.GetAddonByName(addonName, 1);
        return !addon.IsNull && addon.IsReady && addon.IsVisible;
    }

    internal nint GetAddonAddress(string addonName) => gameGui.GetAddonByName(addonName, 1).Address;

    public bool OpenListing(int visualIndex)
    {
        var addon = GetReadyAddon(SellList);
        if (addon == null || visualIndex is < 0 or >= 20)
        {
            return false;
        }

        FireCallback(addon, 0, visualIndex, 1);
        return true;
    }

    public AdjustPriceActionState SelectAdjustPrice()
    {
        var addon = GetReadyAddon(ListingMenu);
        if (addon == null || addon->AtkValuesCount == 0 || addon->AtkValues[0].UInt == 0)
        {
            return AdjustPriceActionState.NotReady;
        }

        var expectedText = dataManager
            .GetExcelSheet<Addon>()
            .GetRow(AdjustPriceAddonRowId)
            .Text
            .ExtractText();
        var entryCount = Math.Min(
            (int)addon->AtkValues[0].UInt,
            Math.Max(0, addon->AtkValuesCount - ContextMenuEntryOffset));
        if (entryCount == 0)
        {
            return AdjustPriceActionState.NotReady;
        }

        var entries = new string?[entryCount];
        for (var index = 0; index < entryCount; index++)
        {
            var value = &addon->AtkValues[ContextMenuEntryOffset + index];
            if (value->Type is not (AtkValueType.String or AtkValueType.ManagedString)
               || value->String.Value == null)
            {
                continue;
            }

            entries[index] = MemoryHelper
                .ReadSeStringNullTerminated((nint)value->String.Value)
                .TextValue;
        }

        var detection = AdjustPriceActionDetector.Detect(expectedText, entries);
        if (detection.State == AdjustPriceActionState.Available)
        {
            FireCallback(addon, 0, detection.EntryIndex, 0);
        }

        return detection.State;
    }

    public bool TryReadSellDialog(out SellDialogSnapshot dialog)
    {
        var addon = GetRetainerSell();
        if (addon == null || addon->AskingPrice == null || addon->ItemName == null)
        {
            dialog = default;
            return false;
        }

        var namePtr = addon->ItemName->NodeText.StringPtr.Value;
        if (namePtr == null)
        {
            dialog = default;
            return false;
        }

        var name = MemoryHelper.ReadSeStringNullTerminated((nint)namePtr).TextValue;
        const char hqMarker = '\uE03C';
        dialog = new SellDialogSnapshot((nint)addon, name.Replace(hqMarker.ToString(), "").Trim(),
            name.Contains(hqMarker), addon->AskingPrice->Value,
            addon->Quantity == null ? null : addon->Quantity->Value);
        return dialog.ItemName.Length > 0 && dialog.UnitPrice >= 0;
    }

    public int? SetListingQuantity(int suggested, int available, int original)
    {
        var addon = GetRetainerSell();
        if (addon == null || addon->Quantity == null)
            return null;

        var input = addon->Quantity;
        var target = Math.Min(suggested, Math.Min(available, input->Data.Max));
        if (target < Math.Max(1, input->Data.Min) || input->Value != original)
            return null;

        if (target == original)
            return target;
        if (input->IsActive)
            return null;

        input->SetValue(target);
        return input->Value == target ? target : null;
    }

    public bool SetAskingPrice(uint price)
    {
        if (price is < 1 or > 999_999_999)
        {
            return false;
        }

        var addon = GetRetainerSell();
        if (addon == null || addon->AskingPrice == null)
        {
            return false;
        }

        addon->AskingPrice->SetValue((int)price);
        return addon->AskingPrice->Value == (int)price;
    }

    public bool ConfirmAskingPrice()
    {
        var addon = GetRetainerSell();
        if (addon == null
           || addon->Confirm == null
           || !addon->Confirm->IsEnabled)
        {
            return false;
        }

        FireCallback(&addon->AtkUnitBase, 0);
        return true;
    }

    public bool CancelSellDialog()
    {
        var addon = GetRetainerSell();
        if (addon == null)
        {
            return true;
        }

        FireCallback(&addon->AtkUnitBase, 1);
        return true;
    }

    public bool CloseContextMenu()
        => CloseAddon(ListingMenu);

    private AddonRetainerSell* GetRetainerSell()
    {
        var addon = gameGui.GetAddonByName(SellDialog, 1);
        return addon.IsNull || !addon.IsReady || !addon.IsVisible
            ? null
            : (AddonRetainerSell*)addon.Address;
    }

    private AtkUnitBase* GetReadyAddon(string name)
    {
        var addon = gameGui.GetAddonByName(name, 1);
        return addon.IsNull || !addon.IsReady || !addon.IsVisible
            ? null
            : (AtkUnitBase*)addon.Address;
    }

    private bool CloseAddon(string name)
    {
        var addon = GetReadyAddon(name);
        if (addon == null)
        {
            return true;
        }

        try
        {
            addon->Close(true);
            return true;
        }
        catch (Exception ex)
        {
            log.Warning(ex, "Failed to close addon {AddonName}.", name);
            return false;
        }
    }

    private static void FireCallback(AtkUnitBase* addon, params int[] values)
    {
        var atkValues = stackalloc AtkValue[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            atkValues[index] = new AtkValue
            {
                Type = AtkValueType.Int,
                Int = values[index],
            };
        }
        addon->FireCallback((uint)values.Length, atkValues, true);
    }
}
