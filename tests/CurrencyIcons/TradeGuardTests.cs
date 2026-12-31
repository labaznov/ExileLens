using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.IO;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Waystones;

// Feed repeated visible tooltips to a real client backed exclusively by the local handler.
internal static class TradeGuardTests
{
    public static async Task Run(Action<string, bool> check)
    {
        await Journal(check);
        await Failures(check);
        await Headers(check);
        await Wider(check);
        foreach (var endpoint in new[] { "search", "fetch", "static" })
            await Limit(check, endpoint);
    }

    private static async Task Journal(Action<string, bool> check)
    {
        var folder = Directory.CreateTempSubdirectory("p8-");
        try
        {
            var clock = new Clock();
            var site = new Market("fetch") { Refuse = false };
            using var trade = new TradeClient(() => new PriceBook("Fixture"), handler: site, clock: clock)
                { Journal = new TradeJournal(folder.FullName, clock) };
            var profile = new WaystoneProfile { Name = "PrivateMarker", TierMin = 14 };
            await trade.ForProfileAsync(profile, "Fixture");
            await trade.ForProfileAsync(profile, "Fixture");
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try { await trade.ForProfileAsync(profile, "Fixture", cancelled.Token); }
            catch (OperationCanceledException) { }
            var file = Path.Combine(folder.FullName, "trade-requests.log");
            string[] lines = File.Exists(file) ? File.ReadAllLines(file) : [];
            check("P8 §1 Profile, cache and pre-cancel account for exactly three network attempts",
                site.Sent == 3 && lines.Length == 6 && lines.All(l => l.Contains("source=Profile") && !l.Contains("PrivateMarker")) &&
                lines[0].Contains("step=Search") && lines[2].Contains("step=Fetch") && lines[4].Contains("step=Static"));
        }
        finally { folder.Delete(true); }
    }

    private static async Task Wider(Action<string, bool> check)
    {
        var folder = Directory.CreateTempSubdirectory("p8-wider-");
        try
        {
            var clock = new Clock();
            var site = new Market("none");
            var book = new PriceBook("Fixture");
            using var trade = new TradeClient(() => book, handler: site, clock: clock)
                { Journal = new TradeJournal(folder.FullName, clock) };
            JsonObject item = new()
            {
                ["rarity"] = "Rare", ["baseType"] = "Ruby Ring",
                ["properties"] = new JsonArray(new JsonObject { ["name"] = "Ring", ["type"] = 109 }),
                ["explicitMods"] = new JsonArray(new JsonObject { ["hash"] = "stat.explicit.stat_1", ["description"] = "+37 to maximum Life" }),
            };
            await trade.QuoteAsync(book, "Owner", item, 10, CancellationToken.None);
            var file = Path.Combine(folder.FullName, "trade-requests.log");
            string[] lines = File.Exists(file) ? File.ReadAllLines(file) : [];
            check("P8 §1 A wider comparison has its own search and fetch source",
                lines.Length == 8 && lines.Take(4).All(s => s.Contains("source=Exact")) && lines.Skip(4).All(s => s.Contains("source=Wider")));
        }
        finally { folder.Delete(true); }
    }

    private static async Task Failures(Action<string, bool> check)
    {
        var folder = Directory.CreateTempSubdirectory("p8-failure-");
        try
        {
            foreach (var outcome in new[] { "network", "stop", "timeout" })
            {
                using var stop = new CancellationTokenSource();
                var clock = new Clock();
                using var client = new TradeClient(() => new PriceBook("Fixture"), handler: new Fault(outcome, stop), clock: clock)
                    { Journal = new TradeJournal(folder.FullName, clock) };
                try { await client.ForProfileAsync(new WaystoneProfile { TierMin = 14 }, "Fixture", stop.Token); }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            }
            var file = Path.Combine(folder.FullName, "trade-requests.log");
            string[] lines = File.Exists(file) ? File.ReadAllLines(file) : [];
            check("P8 §1 Transport failure and in-flight cancellation each close one pair without exception text",
                lines.Length == 6 && lines[1].Contains("status=-2 ") && lines[3].Contains("status=-1 ") &&
                lines.All(s => !s.Contains("SecretMarker")));
            check("P8 §1 A timeout without Stop counts as a transport error", lines.Length == 6 && lines[5].Contains("status=-2 "));
        }
        finally { folder.Delete(true); }
    }

    // Fail inside the transport, once before and once during cancellation.
    private sealed class Fault(string outcome, CancellationTokenSource stop) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (outcome == "timeout")
                throw new TaskCanceledException("SecretMarker");
            if (outcome == "stop")
                stop.Cancel();
            token.ThrowIfCancellationRequested();
            throw new HttpRequestException("SecretMarker");
        }
    }

    private static async Task Headers(Action<string, bool> check)
    {
        var folder = Directory.CreateTempSubdirectory("p8-headers-");
        try
        {
            using var stop = new CancellationTokenSource();
            var clock = new Clock();
            var site = new Slow(stop);
            using var trade = new TradeClient(() => new PriceBook("Fixture"), handler: site, clock: clock)
                { Journal = new TradeJournal(folder.FullName, clock) };
            try
            {
                await trade.TabsAsync("Fixture", "Owner", stop.Token, (_, token) =>
                {
                    stop.Cancel();
                    return Task.FromCanceled(token);
                });
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            var log = File.ReadAllLines(Path.Combine(folder.FullName, "trade-requests.log"));
            check("P8 §§1,3 Stop after headers keeps the refusal even when reading the body would cancel",
                log.Length == 2 && log[1].Contains("status=429") && !site.Body.Read);
            clock.Advance(119);
            var item = new WaystoneReading("Fixture", 13, 3, 10, null, null, null, null, [], false, []);
            var tooltip = await trade.ForAsync(item, null, 10, "Fixture");
            try { await trade.TabsAsync("Fixture", "Owner", CancellationToken.None); }
            catch (TradeNotAskedException) { }
            check("P8 §§3–4 At 119 seconds both tooltip and discovery respect the shared deadline",
                site.Sent == 1 && tooltip.Why == NotAsked.Limit && tooltip.RetryIn == TimeSpan.FromSeconds(1));
            clock.Advance(1);
            await trade.TabsAsync("Fixture", "Owner", CancellationToken.None);
            check("P8 §3 Discovery can send once the original 120 seconds have passed", site.Sent == 2);
        }
        finally { folder.Delete(true); }
    }

    // Transport returning the refusal headers before a stalled body.
    private sealed class Slow(CancellationTokenSource stop) : HttpMessageHandler
    {
        public int Sent { get; private set; }
        public Interrupted Body { get; } = new(stop);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var response = new HttpResponseMessage();
            response.Headers.Add("X-Rate-Limit-Ip", "100:10:60");
            if (++Sent == 1)
            {
                response.StatusCode = HttpStatusCode.TooManyRequests;
                response.Headers.RetryAfter = new(TimeSpan.FromSeconds(120));
                response.Content = Body;
            }
            else
                response.Content = JsonContent.Create(new { total = 0, result = Array.Empty<string>() });
            return Task.FromResult(response);
        }
    }

    // Simulate pressing Stop just as the first byte would be read.
    private sealed class Interrupted(CancellationTokenSource stop) : HttpContent
    {
        public bool Read { get; private set; }
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            Read = true;
            stop.Cancel();
            return Task.FromCanceled(stop.Token);
        }
        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private static async Task Limit(Action<string, bool> check, string endpoint)
    {
        var clock = new Clock();
        var site = new Market(endpoint);
        var book = new PriceBook("Fixture");
        using var folder = new TradeBoundaryTests.Folder();
        using var trade = new TradeClient(() => book, handler: site, clock: clock) { Journal = folder.Journal };
        var item = new WaystoneReading("Fixture", 13, 3, 10, null, null, null, null, [], false, []);
        Task<TradeAnswer> Read(int tier) => trade.ForAsync(item with { Tier = tier }, null, 10, book.League);
        var answer = await Read(13);
        int sent = site.Sent;
        await Read(14);
        check($"P8 §4 An active {endpoint} refusal prevents another background search even for different gear",
            site.Sent == sent && site.Searches == 1);
        if (endpoint == "static")
            check("P8 §4 Static refusal preserves a known price", answer.Price?.Divine == 7);
        for (int i = 0; i < 6; i++)
        {
            clock.Advance();
            await Read(i + 1);
        }
        check($"P8 §4 A persistent {endpoint} refusal caps the whole background chain at three",
            site.Searches == 3 && site.Refusals == 3);
        site.Refuse = false;
        clock.Advance();
        var held = await Read(15);
        check($"P8 §4 A suspended {endpoint} explains manual recovery", held.Why == NotAsked.Suspended &&
            Texts.Languages.All(l => Texts.In(l, "TradeSuspended").Contains("429")));
        var manual = await trade.ForProfileAsync(new WaystoneProfile { TierMin = 12 }, book.League);
        clock.Advance();
        var fresh = await Read(16);
        check($"P8 §4 A successful explicit price request recovers from {endpoint} suspension",
            manual.Price?.Divine == 7 && fresh.Price?.Divine == 7 && site.Searches == 5);
    }

    // Grants exactly one minute between displayed items.
    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(int seconds = 60) => now += TimeSpan.FromSeconds(seconds);
    }

    // No HTTP transport. Distinct responses for the search, fetch and currency endpoints.
    private sealed class Market(string endpoint) : HttpMessageHandler
    {
        public int Sent { get; private set; }
        public int Searches { get; private set; }
        public int Refusals { get; private set; }
        public bool Refuse { get; set; } = true;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Sent++;
            string stage = request.Method == HttpMethod.Post ? "search" :
                request.RequestUri!.AbsolutePath.EndsWith("/static", StringComparison.Ordinal) ? "static" : "fetch";
            if (stage == "search")
                Searches++;
            var response = new HttpResponseMessage();
            response.Headers.Add("X-Rate-Limit-Ip", "100:10:60");
            if (stage == endpoint && Refuse)
            {
                Refusals++;
                response.StatusCode = HttpStatusCode.TooManyRequests;
                response.Headers.RetryAfter = new(TimeSpan.FromSeconds(55));
            }
            else
                response.Content = stage switch
                {
                    "search" => JsonContent.Create(new { id = "k", total = 1, result = new[] { "lot" } }),
                    "fetch" => JsonContent.Create(new { result = new[] { new { listing = new { price = new { amount = 7, currency = "divine" } } } } }),
                    _ => JsonContent.Create(new { result = Array.Empty<string>() }),
                };
            return Task.FromResult(response);
        }
    }
}
