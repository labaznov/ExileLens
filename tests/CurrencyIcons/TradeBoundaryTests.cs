using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Waystones;

// The fake handler inspects the actual files at the moment it receives a request.
internal static class TradeBoundaryTests
{
    public static async Task Run(Action<string, bool> check)
    {
        using var folder = new Folder();
        string path = Path.Combine(folder.Path, "trade-requests.log");
        var book = new PriceBook("Fixture");
        var profile = new WaystoneProfile { TierMin = 14 };
        var site = new Receiver(path);
        using var trade = new TradeClient(() => book, handler: site) { Journal = new TradeJournal(folder.Path, TimeProvider.System) };
        await trade.ForProfileAsync(profile, book.League);
        check("P8 §8 Each attempt is recorded before its handler sees it",
            site.Starts.SequenceEqual(["Search", "Fetch", "Static"]));
        var blocked = new Receiver(path);
        using var other = new TradeClient(() => book, handler: blocked) { Journal = trade.Journal };
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var answer = await other.ForProfileAsync(profile, book.League);
            check("P8 §8 A locked journal prevents profile traffic and explains the failure",
                !answer.Asked && blocked.Sent == 0 && Texts.Has("TradeLogRequired") && answer.Reason() == Texts.Get("TradeLogRequired"));
            string message = "";
            try { await other.TabsAsync(book.League, "Test", default); }
            catch (TradeNotAskedException e) { message = e.Message; }
            check("P8 §8 A locked journal stops discovery before search", blocked.Sent == 0 && message.Length > 0);
        }
        using (File.Open(Path.Combine(folder.Path, "trade-requests.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            await other.ForProfileAsync(profile, book.League);
            check("P8 §9 A busy shared journal stops the overlay before sending", blocked.Sent == 0);
        }
        await other.ForProfileAsync(profile, book.League);
        check("P8 §8 A new command works without a restart once the journal is available", blocked.Sent == 3);
        var missing = new Receiver(path);
        using var bare = new TradeClient(() => book, handler: missing) { Journal = null! };
        await bare.ForProfileAsync(profile, book.League);
        check("P8 §8 A client without a journal cannot dispatch", missing.Sent == 0);
        using var transport = Connecting.Handler();
        using var guarded = new TradeClient(() => book, handler: transport) { Journal = folder.Journal };
        check("P8 §8 Trade cannot follow an unrecorded redirect", !transport.AllowAutoRedirect);
        check("P8 §8 A journal failure has a localised reason", Texts.Has("TradeLogRequired") &&
            Texts.Languages.Select(l => Texts.In(l, "TradeLogRequired")).Distinct().Count() == 3);
    }

    public static async Task Timeout(Action<string, bool> check)
    {
        using var folder = new Folder();
        using var client = new TradeClient(() => null, handler: new Slow()) { Journal = folder.Journal };
        try { await client.TabsAsync("Fixture", "Test", default); }
        catch (CheckerDiscoveryException error) when (error.Key == "CheckerSearchTimeout") { }
        var lines = File.ReadAllLines(Path.Combine(folder.Path, "trade-requests.log"));
        check("P8 §10 A real discovery deadline before headers is a timeout, never a user Stop",
            lines.Length == 2 && lines[1].Contains("status=-2 "));
    }

    // Let the client's own timeout win without network or manual cancellation.
    private sealed class Slow : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            await Task.Delay(TimeSpan.FromSeconds(24), token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    // Keep every test out of the user's profile.
    internal sealed class Folder : IDisposable
    {
        private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("p8-log-");
        public string Path => folder.FullName;
        public TradeJournal Journal => new(Path, TimeProvider.System);
        public void Dispose() => folder.Delete(true);
    }

    // One listing and an empty currency catalogue are enough for all three request types.
    private sealed class Receiver(string path) : HttpMessageHandler
    {
        public int Sent { get; private set; }
        public List<string> Starts { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Sent++;
            string step = request.Method == HttpMethod.Post ? "Search" :
                request.RequestUri!.AbsolutePath.EndsWith("/static", StringComparison.Ordinal) ? "Static" : "Fetch";
            try
            {
                if (File.Exists(path) && File.ReadLines(path).LastOrDefault()?.Contains($"event=start source=Profile step={step} ") == true)
                    Starts.Add(step);
            }
            catch (IOException) { }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = step switch
                {
                    "Search" => JsonContent.Create(new { id = "k", total = 1, result = new[] { "lot" } }),
                    "Fetch" => JsonContent.Create(new { result = new[] { new { listing = new { price = new { amount = 7, currency = "divine" } } } } }),
                    _ => JsonContent.Create(new { result = Array.Empty<string>() }),
                }
            });
        }
    }
}
