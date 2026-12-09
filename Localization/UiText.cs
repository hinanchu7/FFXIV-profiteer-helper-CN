namespace ProfiteerHelper.Localization;

public static class UiText
{
    private static readonly IReadOnlyDictionary<string, (string Chinese, string English)> Texts =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["MinimumPrice"] = ("最低单价", "Minimum unit price"),
            ["AutoFill"] = ("新上架时自动填价", "Fill prices on new listings"),
            ["AutoQuantity"] = ("自动填数量（24 小时笔均）", "Fill quantity from 24-hour sales"),
            ["Preview"] = ("Preview 预览", "Preview"),
            ["Apply"] = ("Apply 全部改价", "Apply all"),
            ["ApplyOne"] = ("改价", "Reprice"),
            ["Stop"] = ("停止", "Stop"),
            ["Item"] = ("在售物品", "Item"),
            ["CurrentPrice"] = ("当前单价", "Current price"),
            ["LowestPrice"] = ("四区最低价", "CN lowest"),
            ["Action"] = ("操作", "Action"),
            ["OpenSellList"] = ("请手动打开雇员的在售列表。", "Open the active retainer's sale list."),
            ["ListingsLoading"] = ("在售列表正在加载，请稍后再试。", "The sale list is loading. Try again shortly."),
            ["NoListings"] = ("当前雇员没有在售物品。", "This retainer has no active listings."),
            ["OwnRetainersUnavailable"] = ("暂时无法读取自有雇员。", "Could not read owned retainers."),
            ["Fetching"] = ("正在查询四区行情…", "Checking prices across four data centers…"),
            ["Applying"] = ("正在调整当前雇员的挂单…", "Updating listings for the current retainer…"),
            ["QuoteUnavailable"] = ("{0} 行情不完整，已跳过。", "Market data unavailable for {0}; skipped."),
            ["MarketIncomplete"] = ("四区行情不完整", "Incomplete market data"),
            ["BelowMinimum"] = ("目标价低于最低单价 {0:N0}，已跳过。", "Target is below the {0:N0} unit-price floor; skipped."),
            ["BelowFloor"] = ("低于最低单价", "Below price floor"),
            ["NoCompetitor"] = ("无有效竞争报价", "No eligible offer"),
            ["ListingGone"] = ("挂单已变化，请重新预览", "Listing changed; preview again"),
            ["NonRepriceable"] = ("该挂单无法改价", "Cannot reprice this listing"),
            ["DialogChanged"] = ("游戏窗口或挂单已变化，请重新预览。", "The game window or listing changed. Preview again."),
            ["UiTimeout"] = ("等待游戏窗口超时。", "Timed out waiting for the game window."),
            ["AckTimeout"] = ("改价结果待确认，请重新预览。", "Price change unconfirmed. Preview again."),
            ["Updated"] = ("已改价", "Updated"),
            ["InternalError"] = ("操作中断，请重新预览。", "Operation interrupted. Preview again."),
            ["ListingItemUnverified"] = ("无法核对上架物品，请手动填写单价。", "Could not verify the item in the listing window. Enter a price manually."),
            ["CheckingNewListing"] = ("正在查询四区行情 · {0}", "Querying the four Chinese data centers · {0}"),
            ["NewListingFilled"] = ("{0} · 单价 {1:N0} 金（{2} / {3}），请核对后点确定。", "{0} · {1:N0} gil each ({2} / {3}). Review and confirm."),
            ["NewListingQuantity"] = ("24 小时成交 {0:N0} 笔 · 笔均向上取整 {1:N0} 件 · 上架数量 {2:N0} 件", "{0:N0} sales in 24 hours · rounded average {1:N0} · listing quantity {2:N0}"),
            ["QuantityHistoryUnavailable"] = ("四区成交数据不完整，请手动填写数量。", "Sales history is incomplete. Enter the quantity manually."),
            ["QuantityNoSales"] = ("24 小时内无同品质成交，请手动填写数量。", "No sales of this quality in 24 hours. Enter the quantity manually."),
            ["QuantityUnchanged"] = ("请手动核对上架数量。", "Review the listing quantity manually."),
        };

    public static string Get(UiLanguage language, string key)
    {
        if (!Texts.TryGetValue(key, out var value))
            return key;
        return language == UiLanguage.Chinese ? value.Chinese : value.English;
    }

    public static string Format(UiLanguage language, string key, params object[] args)
        => string.Format(CultureInfo.CurrentCulture, Get(language, key), args);
}
