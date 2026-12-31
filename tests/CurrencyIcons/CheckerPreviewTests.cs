using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Poe2Pricer.App;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Ui.ViewModels;

// Drive a whole tab through the application adapter with a stalled icon and a synthetic market.
internal static class CheckerPreviewTests
{
    public static async Task Run(Action<string, bool> check)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var book = new PriceBook("L");
            book.AddUniques(JsonNode.Parse("""
                {"core":{"primary":"divine","rates":{"exalted":190,"chaos":9}},
                 "lines":[{"name":"Sun","baseType":"Gold Ring","listingCount":87,"primaryValue":1.7,"corrupted":false}]}
                """)!, "UniqueAccessories");
            var site = new Market();
            using var trade = new TradeClient(() => book, handler: site) { Journal = new TradeJournal(root.FullName, TimeProvider.System) };
            using var icons = new IconStore(root.FullName, fetch: false);
            var editor = new CheckerSettingsViewModel(new CheckerSettings());
            var vm = new CheckerViewModel(editor) { Account = "Owner#246", Unit = "div" };
            CheckerBinding.Connect(vm, trade, () => book, icons, []);
            JsonObject Item(int x, string type, string rarity) => new()
            {
                ["listing"] = new JsonObject
                {
                    ["account"] = new JsonObject { ["name"] = vm.Account },
                    ["stash"] = new JsonObject { ["name"] = "Stash", ["x"] = x, ["y"] = 1 },
                },
                ["item"] = new JsonObject { ["baseType"] = type, ["name"] = rarity == "Unique" ? "Sun" : "",
                    ["rarity"] = rarity, ["w"] = 1, ["h"] = 1, ["id"] = $"id-{x}" },
            };
            var entries = new List<JsonObject> { Item(0, "Gold Ring", "Unique"), Item(2, "Boots", "Normal"), Item(7, "Boots", "Normal") };
            vm.Discover = (l, owner, _) => Task.FromResult(new CheckerTabs(owner, l,
                new Dictionary<string, List<JsonObject>> { ["Stash"] = entries }, false));
            int updates = 0;
            vm.Prepare = () =>
            {
                updates++;
                return Task.FromResult(book);
            };
            await vm.LoadCommand.ExecuteAsync(null);
            check("P2 §4 Discovery requests a single book refresh after idle", updates == 1);
            vm.Selected = vm.Tabs.Single();
            vm.Size = 12;
            var gate = new TaskCompletionSource<System.Windows.Media.ImageSource?>();
            bool first = true;
            vm.Art = (_, _) =>
            {
                if (first)
                {
                    first = false;
                    var ring = vm.Tiles[0];
                    check("P2 §1 A reference is visible before the first icon", ring.Price == "≈1,7");
                    check("P2 §5 A ninja reference has its own source and no seller count",
                        ring.Detail.Contains("poe.ninja") && ring.Count == "" && ring.Frame == CheckerFrame.Gold);
                    vm.Unit = "chaos";
                    check("P2 §5 Local price switches currency without a request", ring.Price == "≈15,3" && site.Types.Count == 0);
                    vm.Unit = "div";
                    return gate.Task;
                }
                return Task.FromResult<System.Windows.Media.ImageSource?>(null);
            };
            var pending = vm.CheckCommand.ExecuteAsync(null);
            check("P2 §1 Slow art cannot hold up comparison requests", site.Types.Count > 0);
            gate.SetResult(null);
            await pending;
            check("P2 §4 A tab requests one refresh regardless of its item count", updates == 2);
            check("P2 §1 A later Ange quote replaces the generic value",
                vm.Tiles[0].Price == "≈7" && vm.Tiles[0].Count == "1" && vm.Tiles[0].Frame == CheckerFrame.Orange);
            check("P2 §1 Items with no price go first", site.Types.FirstOrDefault() == "Boots");
            check("P2 §1 Moving the same base to another slot costs no extra search",
                site.Types.Count(t => t == "Boots") == 1 && vm.Tiles[1].Price == "≈3" && vm.Tiles[2].Price == "≈3");
            int calls = site.Types.Count;
            vm.Art = (_, _) =>
            {
                vm.StopCommand.Execute(null);
                return Task.FromResult<System.Windows.Media.ImageSource?>(null);
            };
            await vm.CheckCommand.ExecuteAsync(null);
            check("P2 §5 Cancelling while loading art keeps all local prices", vm.Tiles.All(t => t.Quote?.Divine > 0) && vm.Idle);
            vm.Art = null;
            await vm.CheckCommand.ExecuteAsync(null);
            check("P2 §1 Cached Ange beats the ninja estimate", vm.Tiles[0].Price == "≈7" && vm.Tiles[0].Detail.Contains("Ange"));
            check("P2 §2 Checking a priced tab again does not query Ange", site.Types.Count == calls);
            check("P2 §5 Cached prices identify Ange and preserve their seller count",
                vm.Tiles[1].Detail.Contains("Ange") && vm.Tiles[1].Count == "1");
            editor.Tolerance = "13";
            await vm.CheckCommand.ExecuteAsync(null);
            check("P2 §3 A different tolerance requests a new quote", site.Types.Count(t => t == "Boots") == 2);
            site.Empty = true;
            editor.Tolerance = "14";
            await vm.CheckCommand.ExecuteAsync(null);
            check("P2 §5 No offers leaves the reference visible", vm.Tiles[0].Price == "≈1,7" && vm.Tiles[1].Price == "?");
            site.Limited = true;
            await vm.CheckCommand.ExecuteAsync(null);
            check("P2 §5 The reference survives a rate limit", vm.Tiles[0].Price == "≈1,7" && vm.Tiles[0].Detail.Contains("poe.ninja") && vm.Idle);
            check("P2 §5 The help identifies the two sources in every language", Texts.Languages.All(l =>
                Texts.In(l, "CheckerHint").Contains("poe.ninja") && Texts.In(l, "CheckerHint").Contains("15")));
        }
        finally
        {
            root.Delete(true);
        }
    }

    // One instant-buyout offer per fixture. Each lookup has a separately recorded search.
    private sealed class Market : HttpMessageHandler
    {
        public bool Limited { get; set; }
        public bool Empty { get; set; }
        public List<string> Types { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (Limited)
                return new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            var reply = new HttpResponseMessage(HttpStatusCode.OK);
            reply.Headers.Add("X-Rate-Limit-Ip", "100:10:60");
            if (request.Method == HttpMethod.Post)
            {
                var query = (await request.Content!.ReadFromJsonAsync<JsonObject>(token))!["query"]!;
                Types.Add(query["type"]!.ToString());
                reply.Content = JsonContent.Create(new { id = "test", total = Empty ? 0 : 1, result = Empty ? Array.Empty<string>() : new[] { "one" } });
            }
            else
            {
                bool ring = Types[^1] == "Gold Ring";
                var lot = new
                {
                    listing = new { account = new { name = "Other#13" }, price = new { amount = ring ? 7 : 3, currency = "divine" } },
                    item = new { baseType = Types[^1], name = ring ? "Sun" : "", rarity = ring ? "Unique" : "Normal" },
                };
                reply.Content = JsonContent.Create(new { result = new[] { lot } });
            }
            return reply;
        }
    }
}
