using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Poe2Pricer.Core.Market;
using Poe2Pricer.App;
using Poe2Pricer.Ui.ViewModels;
using System.IO;

// A public seller can own multiple tabs. A search result can span multiple fetch requests.
internal static class CheckerTradeTests
{
    public static async Task Run(Action<string, bool> check)
    {
        var site = new Market();
        using var folder = new TradeBoundaryTests.Folder();
        using var trade = new TradeClient(() => null, handler: site) { InPerson = () => true, Journal = folder.Journal };
        var tabs = await trade.TabsAsync("Standard", "Test#61", default);
        check("P1 §12 Discovery counts listed items by exact tab", tabs.Tabs.Count == 2 && tabs.Tabs["~price 73 divine"].Count == 10 && tabs.Tabs["Else"].Count == 1);
        check("P1 §13 Discovery fetches ten at a time and reports an incomplete search", tabs.Partial && site.Fetches == 2);
        check("P1 §12 The seller query is never changed by overlay options", site.Searches.Single()["query"]?["status"]?["option"]?.ToString() == "online");
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        try
        {
            await trade.TabsAsync("Standard", "Test#61", stop.Token);
            check("P1 §13 Cancellation stops a check", false);
        }
        catch (OperationCanceledException)
        {
            check("P1 §13 Cancellation stops a check", site.Searches.Count == 1);
        }
        var book = new PriceBook("Standard");
        book.UseCurrencyRate(JsonNode.Parse("""{"core":{"primary":"divine","rates":{"exalted":200,"chaos":8}}}""")!);
        var source = new JsonObject { ["baseType"] = "Ring", ["rarity"] = "Rare" };
        var quote = await trade.QuoteAsync(book, "Test#61", source, 10, default);
        check("P1 §6 A live check excludes owner listings and stops after five other sellers",
            quote.Divine == 3 && quote.Sellers == 5 && site.Fetches == 3);
        check("P1 §6 In-person settings never change a comparison into an ordinary trade",
            site.Searches.Last()["query"]?["status"]?["option"]?.ToString() == "securable");
        var root = Directory.CreateTempSubdirectory();
        try
        {
            using var icons = new IconStore(root.FullName, fetch: false);
            var checker = new CheckerViewModel(new CheckerSettingsViewModel(new CheckerSettings()));
            CheckerBinding.Connect(checker, trade, () => book, icons, ["Chaos Orb"]);
            check("P1 §12 The application sends the active league and exchange exclusions to the checker",
                checker.League() == "Standard" && checker.Exclusions().Contains("Chaos Orb") && checker.Discover is not null && checker.Evaluate is not null);
            check("P1 §2 The icon reader ignores an untrusted source", await checker.Art!("https://example.org/icon.png", default) is null);
        }
        finally
        {
            root.Delete(true);
        }
        site.Blocked = true;
        try
        {
            await trade.TabsAsync("Standard", "Test#61", default);
            check("P1 §13 A rate limit does not look like an empty tab", false);
        }
        catch (TradeNotAskedException)
        {
            check("P1 §13 A rate limit does not look like an empty tab", site.Fetches == 3);
        }
    }

    // Only the paths used by Exile Lens exist in this market.
    private sealed class Market : HttpMessageHandler
    {
        public List<JsonObject> Searches { get; } = [];
        public int Fetches { get; private set; }
        public bool Blocked { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var reply = new HttpResponseMessage();
            reply.Headers.Add("X-Rate-Limit-Ip", "100:10:60");
            if (request.Method == HttpMethod.Post)
            {
                Searches.Add((await request.Content!.ReadFromJsonAsync<JsonObject>(token))!);
                if (Blocked)
                    reply.StatusCode = HttpStatusCode.TooManyRequests;
                reply.Content = JsonContent.Create(new { id = "test", total = 16, result = Enumerable.Range(1, 12).Select(i => i.ToString()) });
            }
            else
            {
                Fetches++;
                var ids = request.RequestUri!.Segments.Last().Split(',');
                if (Searches[^1]["query"]?["status"]?["option"]?.ToString() == "securable")
                {
                    var offers = ids.Select(id => new
                    {
                        listing = new { account = new { name = id == "1" ? "Test#61" : "Account" + id },
                            price = new { amount = id == "1" ? 10 : int.Parse(id) * 200 - 200, currency = "exalted" } },
                        item = new { baseType = "Ring", rarity = "Rare" },
                    });
                    reply.Content = JsonContent.Create(new { result = offers });
                    return reply;
                }
                var result = ids.Select(id => new
                {
                    listing = new { account = new { name = id == "12" ? "Other" : "Test#61" },
                        stash = new { name = id == "11" ? "Else" : "~price 73 divine", x = int.Parse(id) - 1, y = 0 } },
                    item = new { w = 1, h = 1, typeLine = "Ring" },
                });
                reply.Content = JsonContent.Create(new { result });
            }
            return reply;
        }
    }
}
