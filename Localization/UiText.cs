namespace ProfiteerHelper.Localization;

public static class UiText
{
    private static readonly IReadOnlyDictionary<string, (string Chinese, string English)> Texts =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["Title"] = ("profiteer-helper", "profiteer-helper"),
            ["Connection"] = ("AutoRetainer-CN 连接", "AutoRetainer-CN connection"),
            ["Connected"] = ("已连接（协议 v{0}）", "Connected (protocol v{0})"),
            ["Disconnected"] = ("未检测到兼容的 AutoRetainer-CN。", "Compatible AutoRetainer-CN was not detected."),
            ["ProtocolMismatch"] = ("检测到不兼容的桥接协议 v{0}（需要 v{1}）。", "Incompatible bridge protocol v{0} detected (v{1} required)."),
            ["OpenBell"] = ("请在当前角色的主世界打开召唤铃雇员列表。", "Open the summoning-bell retainer list on this character's Home World."),
            ["Retainers"] = ("雇员", "Retainers"),
            ["SelectAll"] = ("全选", "Select all"),
            ["SelectNone"] = ("全不选", "Select none"),
            ["SelectedCount"] = ("已选择 {0}/{1}", "{0}/{1} selected"),
            ["NoRetainers"] = ("暂时无法读取雇员。", "Retainers are not currently available."),
            ["SellingCount"] = ("在售 {0}", "{0} listed"),
            ["Unavailable"] = ("不可用", "Unavailable"),
            ["MinimumPrice"] = ("最低单价", "Minimum unit price"),
            ["AutoFill"] = ("新上架时自动填价", "Fill prices on new listings"),
            ["Preview"] = ("Preview 预览", "Preview"),
            ["Apply"] = ("Apply 改价", "Apply"),
            ["PreviewRunning"] = ("预览中", "Previewing"),
            ["SourceWorld"] = ("最低价来源", "Lowest-price world"),
            ["UploadTime"] = ("行情更新时间", "Market uploaded"),
            ["Previewed"] = ("建议调价", "Price proposed"),
            ["QuoteUnavailable"] = ("{0} 行情不完整，已跳过。", "Market data unavailable for {0}; skipped."),
            ["BelowMinimum"] = ("目标价低于最低单价 {0:N0}，已跳过。", "Target is below the {0:N0} unit-price floor; skipped."),
            ["DialogChanged"] = ("上架或改价窗口已变化，已跳过。", "The listing window changed; skipped."),
            ["OwnRetainersUnavailable"] = ("无法核对自有雇员，已跳过自动填价。", "Could not verify owned retainers; autofill skipped."),
            ["ListingItemUnverified"] = ("无法核对上架物品，请手动填写单价。", "Could not verify the item in the listing window. Enter a price manually."),
            ["CheckingNewListing"] = ("正在查询四区行情 · {0}", "Querying the four Chinese data centers · {0}"),
            ["NewListingFilled"] = ("{0} · 单价 {1:N0} 金（{2} / {3}），请核对后点确定。", "{0} · {1:N0} gil each ({2} / {3}). Review and confirm."),
            ["Pricing"] = ("调价设置", "Pricing"),
            ["Pause"] = ("暂停", "Pause"),
            ["Pausing"] = ("正在安全暂停…", "Pausing at a safe checkpoint…"),
            ["Resume"] = ("继续", "Resume"),
            ["Stop"] = ("停止", "Stop"),
            ["Status"] = ("状态", "Status"),
            ["Idle"] = ("空闲", "Idle"),
            ["Running"] = ("运行中", "Running"),
            ["Paused"] = ("已暂停", "Paused"),
            ["Stopping"] = ("正在停止并清理界面…", "Stopping and cleaning up UI…"),
            ["CurrentRetainer"] = ("当前雇员：{0}", "Current retainer: {0}"),
            ["CurrentItem"] = ("当前物品：{0}", "Current item: {0}"),
            ["Progress"] = ("进度：{0}/{1} 个雇员，{2}/{3} 个物品", "Progress: {0}/{1} retainers, {2}/{3} items"),
            ["Summary"] = ("已修改 {0} · 无需修改 {1} · 跳过 {2} · 错误 {3} · 建议调价 {4}", "Updated {0} · Unchanged {1} · Skipped {2} · Errors {3} · Proposed {4}"),
            ["Log"] = ("本次记录", "Session log"),
            ["Clear"] = ("清空", "Clear"),
            ["NoLog"] = ("尚无记录。", "No session entries yet."),
            ["Time"] = ("时间", "Time"),
            ["Retainer"] = ("雇员", "Retainer"),
            ["Item"] = ("物品", "Item"),
            ["OriginalPrice"] = ("原价", "Original"),
            ["CompetitorPrice"] = ("竞争价", "Competitor"),
            ["TargetPrice"] = ("目标价", "Target"),
            ["Result"] = ("结果", "Result"),
            ["Language"] = ("语言", "Language"),
            ["Chinese"] = ("中文", "Chinese"),
            ["English"] = ("English", "English"),
            ["SelectAtLeastOne"] = ("请至少选择一个雇员。", "Select at least one retainer."),
            ["DependencyRequired"] = ("需要安装并启用带调价桥接的 AutoRetainer-CN。", "AutoRetainer-CN with the pricing bridge must be installed and enabled."),
            ["HomeWorldRequired"] = ("当前角色必须位于主世界。", "The current character must be on their Home World."),
            ["RetainerListRequired"] = ("请先打开召唤铃的雇员列表。", "Open the summoning-bell retainer list first."),
            ["StartRejected"] = ("AutoRetainer-CN 拒绝启动任务：{0}", "AutoRetainer-CN rejected the job: {0}"),
            ["JobStarted"] = ("任务已开始，共选择 {0} 个雇员。", "Job started with {0} selected retainers."),
            ["JobFinished"] = ("任务结束：{0}", "Job ended: {0}"),
            ["Completed"] = ("已完成", "Completed"),
            ["Cancelled"] = ("已取消", "Cancelled"),
            ["RetainerReady"] = ("开始处理雇员 {0}。", "Processing retainer {0}."),
            ["NoListings"] = ("没有在售物品。", "No active listings."),
            ["PartialListings"] = ("游戏界面只读到 {0}/{1} 个在售挂单。", "Only {0}/{1} listings could be read from the game."),
            ["NoCompetitor"] = ("没有有效竞争报价，保留原价。", "No eligible competitor; kept the current price."),
            ["Unchanged"] = ("目标价与当前售价相同。", "Target price matches the current price."),
            ["Updated"] = ("已从 {0:N0} 调整为 {1:N0}（竞争价 {2:N0}）。", "Updated from {0:N0} to {1:N0} (competitor {2:N0})."),
            ["ListingGone"] = ("挂单已售出、撤下或移动，已跳过。", "Listing was sold, removed, or changed; skipped."),
            ["Mannequin"] = ("模特展示物品不支持改价，已跳过。", "Mannequin listing cannot be repriced; skipped."),
            ["NonRepriceable"] = ("该挂单没有“调整价格”入口（例如模特展示物品），已跳过。", "This listing has no Adjust Price action (for example, a mannequin listing); skipped."),
            ["UiTimeout"] = ("等待游戏界面超时。", "Timed out waiting for the game UI."),
            ["AckTimeout"] = ("未能确认服务器已接受新价格。", "Could not verify that the server accepted the new price."),
            ["Stopped"] = ("玩家已停止任务。已确认的价格不会回滚。", "Job stopped by the player. Confirmed prices were not rolled back."),
            ["UnexpectedEnd"] = ("AutoRetainer-CN 提前结束了任务（代码 {0}：{1}）。", "AutoRetainer-CN ended the job early (code {0}: {1})."),
            ["DependencyLost"] = ("与 AutoRetainer-CN 的连接已丢失。", "Lost the AutoRetainer-CN connection."),
            ["HeartbeatTimeout"] = ("调价插件心跳超时。", "The repricer heartbeat timed out."),
            ["InternalError"] = ("内部错误。", "Internal error."),
            ["EnvironmentChanged"] = ("角色、区域或召唤铃状态发生变化，任务已终止。", "Character, territory, or summoning-bell state changed; job aborted."),
            ["MarketbuddyLocked"] = ("已暂停 Marketbuddy 自动化。", "Marketbuddy automation was locked."),
            ["MarketbuddyUnlocked"] = ("已恢复 Marketbuddy 自动化。", "Marketbuddy automation was unlocked."),
            ["Hq"] = ("HQ", "HQ"),
            ["Error"] = ("错误", "Error"),
            ["Skipped"] = ("跳过", "Skipped"),
            ["Info"] = ("信息", "Info"),
            ["Success"] = ("成功", "Success"),
        };

    public static string Get(UiLanguage language, string key)
    {
        if (!Texts.TryGetValue(key, out var value))
        {
            return key;
        }
        return language == UiLanguage.Chinese ? value.Chinese : value.English;
    }

    public static string Format(UiLanguage language, string key, params object[] args)
        => string.Format(CultureInfo.CurrentCulture, Get(language, key), args);
}
