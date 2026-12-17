using System.Net;
using System.Text.Json;
using ProfiteerHelper.Models;
using ProfiteerHelper.Pricing;

namespace ProfiteerHelper.Tests;

public sealed class UniversalisClientTests
{
    private static readonly ItemQuality Sand = new(46246, false);
    private static readonly int[] Worlds =
    [
        1167, 1081, 1042, 1044, 1060, 1173, 1174, 1175, 1172, 1076, 1171, 1170, 1113, 1121,
        1166, 1176, 1043, 1169, 1106, 1045, 1177, 1178, 1179, 1192, 1183, 1180, 1186, 1201
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QueriesChinaOnceForMergedOrSplitCenters(bool split)
    {
        var centers = Worlds.Chunk(split ? 7 : 28).Select(ids => new { region = "中国", worlds = ids })
            .Append(new { region = "繁中服", worlds = new[] { 4028 } });
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 30;
        var handler = new MarketHandler(centers, "46246", new
        {
            itemID = 46246,
            listings = new[]
            {
                new { worldID = 1167, pricePerUnit = 1, retainerName = "Mine" },
                new { worldID = 4028, pricePerUnit = 2, retainerName = "Other" },
                new { worldID = 1201, pricePerUnit = 300, retainerName = "Seller" }
            },
            recentHistory = new[]
            {
                new { worldID = 1167, timestamp = now, quantity = 99 },
                new { worldID = 1201, timestamp = now, quantity = 10 },
                new { worldID = 4028, timestamp = now, quantity = 55 }
            }
        });
        using var client = new UniversalisClient(handler);
        var result = (await client.QueryAsync([Sand], 1167, [new(1, "Mine", 1)], CancellationToken.None, true))[Sand];

        Assert.Equal(1, handler.MarketRequests);
        Assert.Empty(result.UnavailableCenters);
        Assert.Equal(new MarketQuote(300, "中国", "Server", null), result.Lowest);
        Assert.Equal(new SalesSummary(2, 10), result.RecentSales);
    }

    [Theory]
    [InlineData(27, 1167)]
    [InlineData(28, 9999)]
    public async Task RejectsIncompleteCoverageOrMissingHomeWorld(int count, int home)
    {
        var centers = new[] { new { region = "中国", worlds = Worlds.Take(count).Append(1167) } };
        using var client = new UniversalisClient(new MarketHandler(centers, "46246",
            new { itemID = 46246, listings = Array.Empty<object>(), recentHistory = Array.Empty<object>() }));
        var result = (await client.QueryAsync([Sand], (uint)home, [], CancellationToken.None, true))[Sand];
        Assert.Same(MarketQuoteResult.Unavailable, result);
    }

    [Fact]
    public async Task BatchKeepsValidPricesAndSkipsMissingItems()
    {
        var centers = new[] { new { region = "中国", worlds = Worlds } };
        var items = new Dictionary<string, object>
        {
            ["46246"] = new { itemID = 46246, listings = new[] { new { worldID = 1201, pricePerUnit = 300 } } }
        };
        using var client = new UniversalisClient(new MarketHandler(centers, "46246,2", new { items }));
        var missing = new ItemQuality(2, false);
        var results = await client.QueryAsync([Sand, missing], 1167, [], CancellationToken.None);
        Assert.Equal(new MarketQuote(300, "中国", "Server", null), results[Sand].Lowest);
        Assert.Same(MarketQuoteResult.Unavailable, results[missing]);
    }

    private sealed class MarketHandler(object centers, string ids, object market) : HttpMessageHandler
    {
        public int MarketRequests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath);
            object data = path switch
            {
                "/api/v2/data-centers" => centers,
                "/api/v2/worlds" => new Dictionary<int, string> { [1201] = "Server" },
                _ when path == $"/api/v2/中国/{ids}" => market,
                _ => throw new InvalidOperationException(path)
            };
            if (ReferenceEquals(data, market))
                MarketRequests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(data))
            });
        }
    }
}
