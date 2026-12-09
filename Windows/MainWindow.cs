using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using ProfiteerHelper.Localization;
using ProfiteerHelper.Models;
using ProfiteerHelper.Pricing;
using ProfiteerHelper.Services;

namespace ProfiteerHelper.Windows;

public sealed class MainWindow : Window
{
    private readonly Plugin plugin;

    public MainWindow(Plugin plugin)
        : base("profiteer-helper###ProfiteerHelperCurrentRetainer")
    {
        this.plugin = plugin;
        Flags |= ImGuiWindowFlags.NoFocusOnAppearing;
        Size = new Vector2(560, 440);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(450, 240),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public override void Draw()
    {
        var controller = plugin.Controller;
        var configuration = plugin.Configuration;

        ImGui.BeginDisabled(controller.IsRunning);
        var minimum = configuration.MinimumUnitPrice;
        ImGui.SetNextItemWidth(110f * ImGuiHelpers.GlobalScale);
        if (ImGui.InputInt(T("MinimumPrice"), ref minimum, 0, 0))
        {
            configuration.MinimumUnitPrice = minimum;
            plugin.SaveConfiguration();
        }

        var autoFill = configuration.AutoFillNewListings;
        if (ImGui.Checkbox(T("AutoFill"), ref autoFill))
        {
            configuration.AutoFillNewListings = autoFill;
            plugin.SaveConfiguration();
        }

        var autoQuantity = configuration.AutoFillNewListingQuantity;
        if (ImGui.Checkbox(T("AutoQuantity"), ref autoQuantity))
        {
            configuration.AutoFillNewListingQuantity = autoQuantity;
            plugin.SaveConfiguration();
        }
        ImGui.EndDisabled();

        ImGui.Spacing();
        ImGui.BeginDisabled(!controller.CanStart);
        if (ImGui.Button(T("Preview")))
            controller.Start(preview: true);

        ImGui.SameLine();
        if (ImGui.Button(T("Apply")))
            controller.Start(preview: false);
        ImGui.EndDisabled();

        if (controller.CanStop)
        {
            ImGui.SameLine();
            if (ImGui.Button(T("Stop")))
                controller.Stop();
        }

        if (controller.Notice is { } notice)
            ImGui.TextWrapped(T(notice));
        else if (controller.Rows.Count == 0 && !controller.CanStart)
            ImGui.TextDisabled(T("OpenSellList"));

        if (controller.Rows.Count > 0)
            DrawListings(controller);
    }

    private void DrawListings(RepricingController controller)
    {
        ImGui.Spacing();
        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH |
                                     ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingStretchProp;
        if (!ImGui.BeginTable("##CurrentRetainerListings", 4, flags))
            return;

        var scale = ImGuiHelpers.GlobalScale;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(T("Item"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(T("CurrentPrice"), ImGuiTableColumnFlags.WidthFixed, 88f * scale);
        ImGui.TableSetupColumn(T("LowestPrice"), ImGuiTableColumnFlags.WidthFixed, 88f * scale);
        ImGui.TableSetupColumn(T("Action"), ImGuiTableColumnFlags.WidthFixed, 80f * scale);
        ImGui.TableHeadersRow();

        foreach (var row in controller.Rows)
        {
            var listing = row.Listing;
            ImGui.PushID(listing.ContainerIndex);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var name = listing.IsHq ? $"{listing.ItemName} [HQ]" : listing.ItemName;
            ImGui.TextWrapped(listing.Quantity > 1 ? $"{name} ×{listing.Quantity}" : name);
            if (GetListingNote(row) is { } note)
                ImGui.TextDisabled(T(note));

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(FormatPrice(listing.CurrentPrice));

            ImGui.TableNextColumn();
            var lowest = row.Market is { UnavailableCenters.Count: 0 } market ? market.Lowest : null;
            ImGui.TextUnformatted(FormatPrice(lowest?.UnitPrice));

            ImGui.TableNextColumn();
            ImGui.BeginDisabled(!controller.CanStart || listing.IsMannequin || row.Note == "ListingGone");
            if (ImGui.SmallButton(T("ApplyOne")))
                controller.Start(preview: false, selected: row);
            ImGui.EndDisabled();
            ImGui.PopID();
        }
        ImGui.EndTable();
    }

    private string? GetListingNote(ListingPriceRow row)
    {
        if (row.Note != null)
            return row.Note;
        if (row.Listing.IsMannequin)
            return "NonRepriceable";
        if (row.Market == null)
            return null;

        var decision = PriceCalculator.Calculate(row.Listing.CurrentPrice,
            (uint)plugin.Configuration.MinimumUnitPrice, row.Market);
        return decision.Kind switch
        {
            PriceDecisionKind.Unavailable => "MarketIncomplete",
            PriceDecisionKind.NoEligibleCompetitor => "NoCompetitor",
            PriceDecisionKind.BelowMinimum => "BelowFloor",
            _ => null,
        };
    }

    private string T(string key) => UiText.Get(plugin.Configuration.Language, key);

    private static string FormatPrice(uint? price)
        => price is > 0 ? price.Value.ToString("N0", CultureInfo.CurrentCulture) : "—";
}
