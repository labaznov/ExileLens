using System.IO;
using System.Text.Json.Nodes;
using Poe2Pricer.Core.Market;

// Only price summaries should survive an application restart.
internal static class CheckerCacheTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    public static void Run(Action<string, bool> check)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var clock = new Clock();
            var file = Path.Combine(root.FullName, "checker.json");
            var cache = new CheckerCache(file, clock);
            var item = JsonNode.Parse("""
                {"rarity":"Unique","name":"Secret Ring","baseType":"Gold Ring","variant":"Fox","sockets":[{}],
                 "explicitMods":[{"hash":"stat.explicit.stat_2","description":"+77 to maximum Life"}]}
                """)!.AsObject();
            var book = new PriceBook("A");
            book.UseCurrencyRate(JsonNode.Parse("""{"core":{"primary":"divine","rates":{"exalted":187,"chaos":13}}}""")!);
            var quote = new CheckerQuote(new CheckerRates(187, 13), 1.42m, 4, true);
            cache.Save("A", "Owner#519", item, 17, quote);
            string body = File.Exists(file) ? File.ReadAllText(file) : "";
            check("P2 §2 The file has no seller, item or query text", body.Length > 0 && !new[] { "Owner", "Secret", "Gold", "Life", "stat_" }.Any(body.Contains));
            clock.Now = clock.Now.AddMinutes(14);
            var again = new CheckerCache(file, clock);
            CheckerQuote? Find(JsonObject source) => again.Find(book, "owner#519", source, 17);
            check("P2 §2 A restart preserves the exact quote and expansion flag",
                Find(item) is { Divine: 1.42m, Sellers: 4, Expanded: true, Source: CheckerSource.Cache });
            check("P2 §3 A different excluded owner cannot see the previous price", again.Find(book, "Other", item, 17) is null);
            check("P2 §3 A different league cannot reuse the previous price", again.Find(new PriceBook("B"), "Owner#519", item, 17) is null);
            check("P2 §3 Price tolerance belongs to the key", again.Find(book, "Owner#519", item, 10) is null);
            foreach (string field in new[] { "variant", "sockets", "explicitMods", "baseType", "name" })
            {
                var changed = item.DeepClone().AsObject();
                changed.Remove(field);
                check($"P2 §3 Different {field} cannot reuse a quote", Find(changed) is null);
            }
            item["note"] = "~price 73 divine";
            check("P2 §3 Asking price is not a matching criterion", Find(item)?.Divine == 1.42m);
            clock.Now = clock.Now.AddMinutes(1);
            check("P2 §2 Reading does not extend the fifteen minute lifetime", Find(item) is null);
            clock.Now = clock.Now.AddMinutes(-16);
            check("P2 §2 A future entry is not current", new CheckerCache(file, clock).Find(book, "Owner#519", item, 17) is null);
            File.WriteAllText(file, "{");
            var damaged = new CheckerCache(file, clock);
            check("P2 §2 A damaged file is a cache miss", damaged.Find(book, "Owner#519", item, 17) is null);
            damaged.Save("A", "Owner#519", item, 17, quote with { Divine = null, Sellers = 0 });
            check("P2 §2 Missing prices are not persisted", File.ReadAllText(file) == "{");
            var memory = new CheckerCache(root.FullName, clock);
            memory.Save("A", "Owner#519", item, 17, quote);
            check("P2 §2 A failed disk write preserves the in-memory estimate", memory.Find(book, "Owner#519", item, 17)?.Divine == 1.42m);
            var gem = JsonNode.Parse("""{"frameType":4,"typeLine":"Beam","properties":[{"name":"Level","values":[["18",0]]}]}""")!.AsObject();
            memory.Save("A", "Owner#519", gem, 17, quote);
            gem["properties"]![0]!["values"]![0]![0] = "19";
            check("P2 §3 Another gem level cannot reuse an estimate", memory.Find(book, "Owner#519", gem, 17) is null);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
