using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using ProfiteerHelper.Integrations;
using ProfiteerHelper.Localization;
using ProfiteerHelper.Models;

namespace ProfiteerHelper.Windows;

public sealed class MainWindow : Window
{
    private const int RetainerRefreshIntervalMs = 1_000;

    private static readonly Vector4 SuccessColor = new(0.45f, 0.88f, 0.55f, 1f);
    private static readonly Vector4 WarningColor = new(0.95f, 0.76f, 0.30f, 1f);
    private static readonly Vector4 ErrorColor = new(0.95f, 0.42f, 0.42f, 1f);
    private static readonly Vector4 MutedColor = new(0.66f, 0.68f, 0.72f, 1f);

    private readonly Plugin plugin;
    private readonly HashSet<ulong> selectedRetainers = [];
    private IReadOnlyList<RetainerInfo> retainers = [];
    private long lastRetainerRefreshAt;
    private int previousLogCount;
    private bool hasDefaultSelection;

    public MainWindow(Plugin plugin)
        : base("profiteer-helper###ProfiteerHelperMain")
    {
        this.plugin = plugin;
        Flags |= ImGuiWindowFlags.NoFocusOnAppearing;
        Size = new Vector2(1120, 660);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(920, 540),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public override void Draw()
    {
        var language = plugin.Configuration.Language;
        WindowName = $"{T("Title")}###ProfiteerHelperMain";
        RefreshRetainersIfDue();

        var available = ImGui.GetContentRegionAvail();
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var leftWidth = Math.Clamp(available.X * 0.39f, 350f * ImGuiHelpers.GlobalScale, 470f * ImGuiHelpers.GlobalScale);

        if (ImGui.BeginChild("##RepricerControls", new Vector2(leftWidth, 0), true))
        {
            DrawControls(language);
        }
        ImGui.EndChild();

        ImGui.SameLine(0, spacing);

        if (ImGui.BeginChild("##RepricerLog", new Vector2(0, 0), true))
        {
            DrawLog();
        }
        ImGui.EndChild();
    }

    private void DrawControls(UiLanguage language)
    {
        DrawLanguageSelector(language);
        ImGui.Spacing();
        DrawConnection(language);
        ImGui.Spacing();
        DrawPricing();
        ImGui.Spacing();
        DrawRetainerSelection(language);
        ImGui.Spacing();
        DrawRunControls();
        ImGui.Spacing();
        DrawStatus(language);
    }

    private void DrawLanguageSelector(UiLanguage language)
    {
        var index = (int)language;
        var labels = new[]
        {
            UiText.Get(language, "Chinese"),
            UiText.Get(language, "English"),
        };

        ImGui.SetNextItemWidth(180f * ImGuiHelpers.GlobalScale);
        if (ImGui.Combo($"{T("Language")}##Language", ref index, labels, labels.Length))
        {
            plugin.Configuration.Language = (UiLanguage)Math.Clamp(index, 0, 1);
            plugin.SaveConfiguration();
        }
    }

    private void DrawConnection(UiLanguage language)
    {
        DrawSectionTitle(T("Connection"));

        if (plugin.Bridge.TryGetProtocolVersion(out var protocolVersion))
        {
            if (protocolVersion == AutoRetainerBridgeClient.RequiredProtocolVersion)
            {
                ImGui.TextColored(SuccessColor, UiText.Format(language, "Connected", protocolVersion));
            }
            else
            {
                ImGui.TextColored(
                    ErrorColor,
                    UiText.Format(
                        language,
                        "ProtocolMismatch",
                        protocolVersion,
                        AutoRetainerBridgeClient.RequiredProtocolVersion));
            }
        }
        else
        {
            ImGui.TextColored(ErrorColor, T("Disconnected"));
        }

        if (!plugin.Controller.IsRunning && !plugin.Addons.IsReadyVisible("RetainerList"))
        {
            ImGui.TextWrapped(T("OpenBell"));
        }
    }

    private void DrawRetainerSelection(UiLanguage language)
    {
        DrawSectionTitle(T("Retainers"));
        var editingDisabled = plugin.Controller.IsRunning;

        if (editingDisabled)
        {
            ImGui.BeginDisabled();
        }

        if (ImGui.Button(T("SelectAll")))
        {
            selectedRetainers.Clear();
            foreach (var retainer in retainers.Where(retainer => retainer.Available))
            {
                selectedRetainers.Add(retainer.Id);
            }
        }

        ImGui.SameLine();
        if (ImGui.Button(T("SelectNone")))
        {
            selectedRetainers.Clear();
        }

        ImGui.SameLine();
        ImGui.TextDisabled(UiText.Format(language, "SelectedCount", selectedRetainers.Count, retainers.Count));

        var listHeight = MathF.Min(
            190f * ImGuiHelpers.GlobalScale,
            MathF.Max(110f * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().Y * 0.33f));
        if (ImGui.BeginChild("##RetainerSelection", new Vector2(0, listHeight), true))
        {
            if (retainers.Count == 0)
            {
                ImGui.TextWrapped(T("NoRetainers"));
            }
            else
            {
                foreach (var retainer in retainers)
                {
                    var selected = selectedRetainers.Contains(retainer.Id);
                    if (!retainer.Available)
                    {
                        ImGui.BeginDisabled();
                    }

                    if (ImGui.Checkbox($"{retainer.Name}##Retainer{retainer.Id}", ref selected))
                    {
                        if (selected)
                        {
                            selectedRetainers.Add(retainer.Id);
                        }
                        else
                        {
                            selectedRetainers.Remove(retainer.Id);
                        }
                    }

                    if (!retainer.Available)
                    {
                        ImGui.EndDisabled();
                    }

                    ImGui.SameLine();
                    var detail = UiText.Format(language, "SellingCount", retainer.MarketItemCount);
                    if (!retainer.Available)
                    {
                        detail = $"{detail} · {T("Unavailable")}";
                    }
                    ImGui.TextColored(MutedColor, detail);
                }
            }
        }
        ImGui.EndChild();

        if (editingDisabled)
        {
            ImGui.EndDisabled();
        }
    }

    private void DrawPricing()
    {
        DrawSectionTitle(T("Pricing"));
        ImGui.BeginDisabled(plugin.Controller.IsRunning);
        var minimum = plugin.Configuration.MinimumUnitPrice;
        ImGui.SetNextItemWidth(135f * ImGuiHelpers.GlobalScale);
        if (ImGui.InputInt(T("MinimumPrice"), ref minimum, 0, 0))
        {
            plugin.Configuration.MinimumUnitPrice = Math.Clamp(minimum, 1, 999_999_999);
            plugin.SaveConfiguration();
        }

        var autoFill = plugin.Configuration.AutoFillNewListings;
        if (ImGui.Checkbox(T("AutoFill"), ref autoFill))
        {
            plugin.Configuration.AutoFillNewListings = autoFill;
            plugin.SaveConfiguration();
        }
        ImGui.EndDisabled();
    }

    private void DrawRunControls()
    {
        var controller = plugin.Controller;
        var buttonWidth = 100f * ImGuiHelpers.GlobalScale;

        if (!controller.IsRunning)
        {
            if (ImGui.Button(T("Preview"), new Vector2(buttonWidth, 0)))
                controller.Start(selectedRetainers, preview: true);

            ImGui.SameLine();
            if (ImGui.Button(T("Apply"), new Vector2(buttonWidth, 0)))
                controller.Start(selectedRetainers, preview: false);
            return;
        }

        if (controller.IsPaused)
        {
            if (ImGui.Button(T("Resume"), new Vector2(buttonWidth, 0)))
            {
                controller.Resume();
            }
        }
        else
        {
            if (controller.PausePending)
            {
                ImGui.BeginDisabled();
            }
            if (ImGui.Button(T("Pause"), new Vector2(buttonWidth, 0)))
            {
                controller.RequestPause();
            }
            if (controller.PausePending)
            {
                ImGui.EndDisabled();
            }
        }

        ImGui.SameLine();
        if (controller.IsStopping)
        {
            ImGui.BeginDisabled();
        }
        if (ImGui.Button(T("Stop"), new Vector2(buttonWidth, 0)))
        {
            controller.RequestStop();
        }
        if (controller.IsStopping)
        {
            ImGui.EndDisabled();
        }
    }

    private void DrawStatus(UiLanguage language)
    {
        var controller = plugin.Controller;
        DrawSectionTitle(T("Status"));

        var stateText = !controller.IsRunning
            ? T("Idle")
            : controller.IsStopping
                ? T("Stopping")
                : controller.IsPaused
                    ? T("Paused")
                    : controller.PausePending
                        ? T("Pausing")
                        : T(controller.IsPreview ? "PreviewRunning" : "Running");
        var stateColor = controller.IsStopping
            ? WarningColor
            : controller.IsRunning
                ? SuccessColor
                : MutedColor;
        ImGui.TextColored(stateColor, stateText);

        if (!string.IsNullOrWhiteSpace(controller.LastStatus))
        {
            ImGui.TextWrapped(controller.LastStatus);
        }

        if (controller.IsRunning || controller.TotalRetainers > 0)
        {
            ImGui.TextUnformatted(
                UiText.Format(
                    language,
                    "Progress",
                    controller.CurrentRetainerNumber,
                    controller.TotalRetainers,
                    controller.CurrentItemNumber,
                    controller.TotalItems));

            var progress = controller.TotalRetainers == 0
                ? 0f
                : Math.Clamp((float)controller.ProcessedRetainers / controller.TotalRetainers, 0f, 1f);
            ImGui.ProgressBar(progress, new Vector2(-1, 0), string.Empty);
        }

        if (!string.IsNullOrWhiteSpace(controller.CurrentRetainerName))
        {
            ImGui.TextWrapped(UiText.Format(language, "CurrentRetainer", controller.CurrentRetainerName));
        }
        if (!string.IsNullOrWhiteSpace(controller.CurrentItemName))
        {
            ImGui.TextWrapped(UiText.Format(language, "CurrentItem", controller.CurrentItemName));
        }

        var summary = controller.Summary;
        ImGui.TextWrapped(
            UiText.Format(
                language,
                "Summary",
                summary.Updated,
                summary.Unchanged,
                summary.Skipped,
                summary.Errors,
                summary.Previewed));
    }

    private void DrawLog()
    {
        if (!ImGui.CollapsingHeader($"{T("Log")}###SessionLog"))
            return;

        if (ImGui.Button(T("Clear")))
        {
            plugin.Controller.ClearLog();
        }

        ImGui.Spacing();
        var entries = plugin.Controller.Entries;
        if (entries.Count == 0)
        {
            ImGui.TextColored(MutedColor, T("NoLog"));
            previousLogCount = 0;
            return;
        }

        const ImGuiTableFlags flags =
            ImGuiTableFlags.BordersInnerV
            | ImGuiTableFlags.BordersOuter
            | ImGuiTableFlags.RowBg
            | ImGuiTableFlags.Resizable
            | ImGuiTableFlags.ScrollX
            | ImGuiTableFlags.ScrollY
            | ImGuiTableFlags.SizingFixedFit;

        if (ImGui.BeginTable("##SessionLogTable", 9, flags, new Vector2(0, ImGui.GetContentRegionAvail().Y)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn(T("Time"), ImGuiTableColumnFlags.WidthFixed, 66f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn(T("Retainer"), ImGuiTableColumnFlags.WidthFixed, 105f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn(T("Item"), ImGuiTableColumnFlags.WidthFixed, 150f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn(T("OriginalPrice"), ImGuiTableColumnFlags.WidthFixed, 80f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn(T("CompetitorPrice"), ImGuiTableColumnFlags.WidthFixed, 80f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn(T("TargetPrice"), ImGuiTableColumnFlags.WidthFixed, 80f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn(T("Result"), ImGuiTableColumnFlags.WidthFixed, 230f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn(T("SourceWorld"), ImGuiTableColumnFlags.WidthFixed, 130f * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn(T("UploadTime"), ImGuiTableColumnFlags.WidthFixed, 120f * ImGuiHelpers.GlobalScale);
            ImGui.TableHeadersRow();

            foreach (var entry in entries)
            {
                ImGui.TableNextRow();
                DrawCell(entry.Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture));
                DrawCell(string.IsNullOrEmpty(entry.RetainerName) ? "—" : entry.RetainerName);

                var itemName = string.IsNullOrEmpty(entry.ItemName) ? "—" : entry.ItemName;
                if (entry.IsHq && itemName != "—")
                {
                    itemName = $"{itemName} [HQ]";
                }
                DrawCell(itemName);
                DrawCell(FormatPrice(entry.OldPrice));
                DrawCell(FormatPrice(entry.CompetitorPrice));
                DrawCell(FormatPrice(entry.TargetPrice));

                ImGui.TableNextColumn();
                ImGui.TextColored(LogColor(entry.Level), entry.Message);
                DrawCell(entry.Quote is { } quote ? $"{quote.DataCenter} / {quote.WorldName}" : "—");
                DrawCell(entry.Quote?.UploadedAt?.ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.CurrentCulture) ?? "—");
            }

            if (entries.Count != previousLogCount)
            {
                ImGui.SetScrollHereY(1f);
            }
            ImGui.EndTable();
        }

        previousLogCount = entries.Count;
    }

    private void RefreshRetainersIfDue()
    {
        if (plugin.Controller.IsRunning)
        {
            return;
        }

        var now = Environment.TickCount64;
        if (now - lastRetainerRefreshAt < RetainerRefreshIntervalMs)
        {
            return;
        }

        lastRetainerRefreshAt = now;
        try
        {
            retainers = plugin.DataReader.ReadRetainers();
            var knownIds = retainers.Where(retainer => retainer.Available).Select(retainer => retainer.Id).ToHashSet();
            selectedRetainers.RemoveWhere(retainerId => !knownIds.Contains(retainerId));
            if (!hasDefaultSelection && knownIds.Count > 0)
            {
                selectedRetainers.UnionWith(knownIds);
                hasDefaultSelection = true;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Failed to refresh retainer list for the repricer UI.");
            retainers = [];
            selectedRetainers.Clear();
        }
    }

    private void DrawSectionTitle(string text)
    {
        ImGui.TextColored(new Vector4(0.78f, 0.84f, 0.95f, 1f), text);
        ImGui.Separator();
    }

    private static void DrawCell(string text)
    {
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(text);
    }

    private static string FormatPrice(uint? value)
        => value.HasValue ? value.Value.ToString("N0", CultureInfo.CurrentCulture) : "—";

    private static Vector4 LogColor(SessionLogLevel level)
        => level switch
        {
            SessionLogLevel.Success or SessionLogLevel.Preview => SuccessColor,
            SessionLogLevel.Skipped => WarningColor,
            SessionLogLevel.Error => ErrorColor,
            _ => Vector4.One,
        };

    private string T(string key)
        => UiText.Get(plugin.Configuration.Language, key);
}
