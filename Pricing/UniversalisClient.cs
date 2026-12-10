using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ProfiteerHelper.Models;

namespace ProfiteerHelper.Pricing;

internal sealed class UniversalisClient : IDisposable
{
    private static readonly string[] Centers = ["陆行鸟", "莫古力", "猫小胖", "豆豆柴"];
    private const string ItemFields =
        "itemID,worldUploadTimes,listings.pricePerUnit,listings.hq,listings.worldID," +
        "listings.worldName,listings.retainerID,listings.retainerName,listings.onMannequin";
    private const string SalesFields =
        "recentHistory.timestamp,recentHistory.quantity,recentHistory.worldID,recentHistory.hq";
    private const int SalesEntryLimit = 99_999;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly HttpClient http = new(new HttpClientHandler
    {
        AutomaticDecompression = DecompressionMethods.All,
    })
    {
        BaseAddress = new Uri("https://universalis.app/api/v2/"),
        Timeout = TimeSpan.FromSeconds(12),
    };

    public UniversalisClient()
    {
        var version = typeof(UniversalisClient).Assembly.GetName().Version?.ToString(3) ?? "1.0.4";
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"profiteer-helper/{version}");
    }

    public async Task<IReadOnlyDictionary<ItemQuality, MarketQuoteResult>> QueryAsync(
        IReadOnlyCollection<ItemQuality> requested,
        uint homeWorldId,
        IReadOnlyList<RetainerInfo> ownedRetainers,
        CancellationToken cancellationToken,
        bool includeRecentSales = false)
    {
        var keys = requested.Distinct().ToArray();
        if (keys.Length == 0)
            return new Dictionary<ItemQuality, MarketQuoteResult>();

        var itemIds = keys.Select(key => key.ItemId).Distinct().ToArray();
        if (itemIds.Length > 100)
            throw new ArgumentOutOfRangeException(nameof(requested));

        var salesEnd = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var membershipTask = GetAsync<DataCenter[]>("data-centers", cancellationToken);
        var worldsTask = GetAsync<Dictionary<uint, string>>("worlds", cancellationToken);
        var marketTasks = Centers.Select(center =>
            QueryCenterAsync(center, itemIds, includeRecentSales, cancellationToken)).ToArray();
        await Task.WhenAll(marketTasks.Cast<Task>().Append(membershipTask).Append(worldsTask)).ConfigureAwait(false);

        var membership = (await membershipTask.ConfigureAwait(false) ?? [])
            .Where(center => Centers.Contains(center.Name, StringComparer.Ordinal) && center.Worlds.Length > 0)
            .ToDictionary(center => center.Name, center => center.Worlds.ToHashSet(), StringComparer.Ordinal);
        var worldNames = await worldsTask.ConfigureAwait(false) ?? new Dictionary<uint, string>();

        var ownedNames = ownedRetainers.Select(retainer => retainer.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ownedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var retainer in ownedRetainers)
        {
            var id = retainer.Id.ToString(CultureInfo.InvariantCulture);
            ownedIds.Add(id);
            ownedIds.Add(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id))));
        }

        var results = new Dictionary<ItemQuality, MarketQuoteResult>();
        foreach (var key in keys)
        {
            var failedCenters = new List<string>();
            MarketQuote? best = null;
            List<int>? quantities = includeRecentSales ? [] : null;
            for (var index = 0; index < Centers.Length; index++)
            {
                var center = Centers[index];
                var market = await marketTasks[index].ConfigureAwait(false);
                if (!membership.TryGetValue(center, out var worldIds) || market == null ||
                    !market.TryGetValue(key.ItemId, out var item))
                {
                    failedCenters.Add(center);
                    quantities = null;
                    continue;
                }

                if (quantities != null)
                {
                    if (item.RecentHistory is { Length: < SalesEntryLimit } history)
                        quantities.AddRange(SalesQuantityCalculator.GetEligibleQuantities(history, worldIds, key.IsHq, salesEnd));
                    else
                        quantities = null;
                }

                if (item.Listings == null)
                {
                    failedCenters.Add(center);
                    continue;
                }

                foreach (var listing in item.Listings)
                {
                    if (listing.Hq != key.IsHq || listing.OnMannequin || listing.PricePerUnit is 0 or > 999_999_999 ||
                        !worldIds.Contains(listing.WorldId) ||
                        (listing.WorldId == homeWorldId && IsOwnOrUnidentified(listing, ownedIds, ownedNames)))
                    {
                        continue;
                    }

                    var worldName = string.IsNullOrWhiteSpace(listing.WorldName)
                        ? worldNames.GetValueOrDefault(listing.WorldId, $"#{listing.WorldId}")
                        : listing.WorldName;
                    var timestamp = item.WorldUploadTimes?.GetValueOrDefault(listing.WorldId) ?? 0;
                    DateTimeOffset? uploaded = timestamp is > 0 and <= 253402300799999
                        ? DateTimeOffset.FromUnixTimeMilliseconds(timestamp)
                        : null;
                    if (best == null || listing.PricePerUnit < best.UnitPrice ||
                        (listing.PricePerUnit == best.UnitPrice && uploaded.HasValue &&
                         (!best.UploadedAt.HasValue || uploaded > best.UploadedAt)))
                    {
                        best = new MarketQuote(listing.PricePerUnit, center, worldName, uploaded);
                    }
                }
            }
            SalesSummary? sales = quantities == null ? null : SalesQuantityCalculator.Summarize(quantities);
            results.Add(key, new MarketQuoteResult(best, failedCenters, sales));
        }
        return results;
    }

    private static bool IsOwnOrUnidentified(Listing listing, HashSet<string> ids, HashSet<string> names)
        => (!string.IsNullOrEmpty(listing.RetainerId) && ids.Contains(listing.RetainerId))
           || (!string.IsNullOrEmpty(listing.RetainerName) && names.Contains(listing.RetainerName))
           || (string.IsNullOrEmpty(listing.RetainerName) && !ulong.TryParse(listing.RetainerId, out _));

    private async Task<Dictionary<uint, ItemMarket>?> QueryCenterAsync(
        string center,
        uint[] itemIds,
        bool includeRecentSales,
        CancellationToken cancellationToken)
    {
        var query = includeRecentSales
            // Include a small allowance for requests arriving after salesEnd. Filtering uses the exact 24-hour window.
            ? $"entries={SalesEntryLimit}&entriesWithin={SalesQuantityCalculator.DaySeconds + 60}"
            : "entries=0";
        var itemFields = includeRecentSales ? ItemFields + "," + SalesFields : ItemFields;
        var path = $"{Uri.EscapeDataString(center)}/{string.Join(",", itemIds)}?{query}&fields=";
        if (itemIds.Length == 1)
        {
            var item = await GetAsync<ItemMarket>(path + itemFields, cancellationToken).ConfigureAwait(false);
            return item?.ItemId == itemIds[0] ? new Dictionary<uint, ItemMarket> { [item.ItemId] = item } : null;
        }

        var fields = string.Join(',', itemFields.Split(',').Select(field => "items." + field));
        var response = await GetAsync<MultiItemMarket>(path + fields, cancellationToken).ConfigureAwait(false);
        return response?.Items;
    }

    private async Task<T?> GetAsync<T>(string path, CancellationToken cancellationToken) where T : class
    {
        try
        {
            // Request fresh data from Universalis on every operation. Upload time is supplied by the API.
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.CacheControl = new() { NoCache = true };
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<T>(body, JsonOptions, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or System.IO.IOException ||
                                          exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    public void Dispose() => http.Dispose();

    private sealed record DataCenter(string Name, uint[] Worlds);
    private sealed record MultiItemMarket(Dictionary<uint, ItemMarket>? Items);
    private sealed record ItemMarket(
        uint ItemId,
        Listing[]? Listings,
        Dictionary<uint, long>? WorldUploadTimes,
        MarketSale[]? RecentHistory);
    private sealed record Listing(uint PricePerUnit, uint WorldId, string? WorldName,
        bool Hq, bool OnMannequin, string? RetainerId, string? RetainerName);
}
