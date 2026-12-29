using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Poe2Pricer.Core.Market;

// This category intentionally has two different bases under one name.
internal static class CheckerReferenceTests
{
    public static async Task Run(Action<string, bool> check)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var site = new Ninja();
            using var client = new NinjaClient(root.FullName, site, TimeSpan.Zero);
            var book = await client.PricesAsync("L");
            var item = JsonNode.Parse("""{"name":"Sun","rarity":"Unique","baseType":"Gold Ring"}""")!.AsObject();
            var now = DateTimeOffset.UtcNow;
            check("P2 §4 The checker chooses the stated base", book.Reference(item, now) is { Divine: 1.7m, Source: CheckerSource.Ninja });
            check("P2 §4 Ritual keeps the most listed version", book.Find("Sun")?.Divine == 7.9m);
            item["variant"] = "Dawn";
            check("P2 §4 An unlisted variant has no estimate", book.Reference(item, now) is null);
            item.Remove("variant");
            item["corrupted"] = true;
            check("P2 §4 Corruption must match", book.Reference(item, now) is null);
            item.Remove("corrupted");
            item["rarity"] = "Rare";
            check("P2 §4 Rare names cannot match a unique", book.Reference(item, now) is null);
            item["rarity"] = "Unique";
            item["name"] = "Moon";
            check("P2 §4 An ambiguous price is skipped", book.Reference(item, now) is null);
            item["name"] = "Sun";
            check("P2 §4 A clock rollback does not authorize future data", book.Reference(item, now.AddMinutes(-1)) is null);
            string file = Path.Combine(root.FullName, "L", "UniqueAccessories.json");
            var cached = JsonNode.Parse(File.ReadAllText(file))!;
            cached["FetchedAt"] = now.AddMinutes(-16);
            File.WriteAllText(file, cached.ToJsonString());
            site.Offline = true;
            book = await client.PricesAsync("L");
            check("P2 §4 Offline fallback keeps the real category timestamp",
                book.Reference(item, DateTimeOffset.UtcNow) is null && book.Find("Sun")?.Divine == 7.9m);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private sealed class Ninja : HttpMessageHandler
    {
        public bool Offline { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (Offline)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            var json = request.RequestUri!.Query.EndsWith("=UniqueAccessories") ? """
                {"core":{"primary":"divine","rates":{"exalted":190,"chaos":9}},"lines":[
                 {"name":"Sun","baseType":"Gold Ring","primaryValue":1.7,"listingCount":21,"corrupted":false},
                 {"name":"Sun","baseType":"Iron Ring","primaryValue":7.9,"listingCount":87,"corrupted":false},
                 {"name":"Moon","baseType":"Gold Ring","primaryValue":9.2,"listingCount":52,"corrupted":false},
                 {"name":"Moon","baseType":"Gold Ring","primaryValue":6.2,"listingCount":11,"corrupted":false}]}
                """ : """{"lines":[]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(JsonNode.Parse(json)) });
        }
    }
}
