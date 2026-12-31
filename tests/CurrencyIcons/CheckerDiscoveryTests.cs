using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Ui.ViewModels;

// Drive Find tabs from the command through the real trade client, with no network or history file.
internal static class CheckerDiscoveryTests
{
    public static async Task Run(Action<string, bool> check)
    {
        const string query = """{"query":{"status":{"option":"online"},"filters":{"trade_filters":{"filters":{"account":{"input":"Sample#71"}}}}},"sort":{"indexed":"desc"}}""";
        const string path = "POST /api/trade2/search/poe2/Test%20League " + query;
        const string complex = """{"error":{"code":2,"message":"Query is too complex. Private Sample#71 https://example.invalid/?token=secret"}}""";
        const string empty = """{"id":"k","result":[],"total":0}""";
        const string search = """{"id":"k","result":["one","two"],"total":3}""";
        const string page = """{"result":[{"listing":{"account":{"name":"Sample#71"},"stash":{"name":"First"}},"item":{}}]}""";
        const string fetch = "GET /api/trade2/fetch/one,two?query=k&realm=poe2 ";
        var before = Texts.Language;
        try
        {
            foreach (var language in Texts.Languages)
            {
                Texts.Language = language;
                check($"P7 §3 {language} diagnostics use local messages", Texts.Get("CheckerSearchComplex").Contains(language switch
                {
                    "ru" => "сложности",
                    "de" => "komplex",
                    _ => "too complex"
                }));
                using var loaded = new Site(Reply(search), Reply(page), Reply(complex, 400));
                await loaded.Load();
                check($"P7 §1 {language} request, order and incomplete page", loaded.Requests.SequenceEqual([path, fetch]) &&
                    loaded.View.Tabs.SingleOrDefault()?.Name == "First" && loaded.View.Status.Contains(Texts.Get("CheckerPartial")));
                loaded.View.Selected = loaded.View.Tabs.Single();
                await loaded.Load();
                check($"P7 §§2–4 {language} complexity clears the previous result without fetch or retry",
                    loaded.Requests.SequenceEqual([path, fetch, path]) && loaded.View.Selected == null &&
                    loaded.View.Tabs.Count == 0 && loaded.View.Idle && loaded.View.Timer == "" &&
                    loaded.View.Status == Texts.Get("CheckerSearchComplex") && loaded.View.Status.Contains("400") &&
                    !loaded.View.Status.Contains("Sample") && !loaded.View.Status.Contains("secret") && !loaded.View.Status.Contains("http"));
                using var missing = new Site(Reply(empty));
                await missing.Load();
                check($"P7 §1 {language} empty search has no fetch", missing.Requests.SequenceEqual([path]) &&
                    missing.View.Status == Texts.Get("CheckerEmpty") && missing.View.Tabs.Count == 0);
                using var partial = new Site(Reply(empty.Replace("total\":0", "total\":2")));
                await partial.Load();
                check($"P7 §1 {language} incomplete empty results are marked", partial.View.Status.Contains(Texts.Get("CheckerPartial")) &&
                    partial.View.Status != Texts.Get("CheckerEmpty"));
                using var failed = new Site(Reply(search), Reply(complex, 400));
                await failed.Load();
                check($"P7 §3 {language} fetch rejection has its own stage", failed.Requests.SequenceEqual([path, fetch]) &&
                    failed.View.Status == Texts.Get("CheckerFetchRejected") && failed.View.Status.Contains("400"));
                using var offline = new Site(() => throw new HttpRequestException("Sample#71 secret"));
                await offline.Load();
                check($"P7 §3 {language} connection failure is safe", offline.View.Status == Texts.Get("CheckerSearchNetwork") &&
                    offline.Requests.SequenceEqual([path]));
                using var timeout = new Site(() => throw new TaskCanceledException("secret", new TimeoutException()));
                await timeout.Load();
                check($"P7 §3 {language} timeout is distinct from Stop", timeout.View.Status == Texts.Get("CheckerSearchTimeout") &&
                    timeout.Requests.SequenceEqual([path]));
            }

            foreach (var (label, body) in new[] {
                ("empty", ""), ("malformed", "{"), ("code", complex.Replace("code\":2", "code\":7")),
                ("text", complex.Replace("Query is too complex.", "Invalid input")), ("shape", """{"error":[]}"""),
                ("string code", complex.Replace("code\":2", "code\":\"2\"")), ("large", complex + new string(' ', 4096)),
                ("duplicate", complex.Replace("code\":2", "code\":7,\"code\":2"))
            })
            {
                using var site = new Site(Reply(body, 400));
                await site.Load();
                check($"P7 §2 {label} falls back to one generic 400", site.View.Status == Texts.Get("CheckerSearchRejected") &&
                    site.View.Status.Contains("400") && site.Requests.SequenceEqual([path]));
            }
            foreach (var (label, response) in new[] {
                ("missing result", """{"id":"k"}"""), ("wrong identifier type", """{"result":[7]}"""),
                ("null identifier", """{"result":[null]}"""), ("invalid count", """{"result":[],"total":"private"}""")
            })
            {
                using var bad = new Site(Reply(response));
                await bad.Load();
                check($"P7 §3 {label} is a search error", bad.View.Status == Texts.Get("CheckerSearchInvalid") &&
                    bad.Requests.SequenceEqual([path]) && bad.View.Tabs.Count == 0);
            }
            foreach (var (label, response, key) in new (string, Func<HttpResponseMessage>, string)[]
            {
                ("timeout", () => throw new TaskCanceledException("private", new TimeoutException()), "CheckerFetchTimeout"),
                ("network", () => throw new HttpRequestException("Sample#71 secret"), "CheckerFetchNetwork")
            })
            {
                using var failed = new Site(Reply(search), response);
                await failed.Load();
                check($"P7 §3 {label} during fetch is distinct from a search failure", failed.View.Status == Texts.Get(key) &&
                    failed.Requests.SequenceEqual([path, fetch]) && failed.View.Tabs.Count == 0);
            }
            using var brokenPage = new Site(Reply(search), Reply("{}"));
            await brokenPage.Load();
            check("P7 §3 Missing listings are a fetch error", brokenPage.View.Status == Texts.Get("CheckerFetchInvalid") &&
                brokenPage.Requests.SequenceEqual([path, fetch]) && brokenPage.View.Tabs.Count == 0);
            using var invalid = new Site(Reply("{"));
            await invalid.Load();
            check("P7 §3 A broken success is a search error", invalid.View.Status == Texts.Get("CheckerSearchInvalid") &&
                invalid.Requests.SequenceEqual([path]));
            using var different = new Site(Reply(complex, 500));
            await different.Load();
            check("P7 §2 A different status cannot imply query complexity", different.View.Status == Texts.Get("CheckerSearchInvalid") &&
                different.Requests.SequenceEqual([path]));
            using var large = new Site(Reply(complex + new string(' ', 100000), 400));
            await large.Load();
            check("P7 §2 Oversized bodies are not consumed", large.Bytes <= 4096 &&
                large.View.Status == Texts.Get("CheckerSearchRejected"));
            using var stale = new Site(Reply(complex, 400));
            stale.OnRequest = () => stale.View.StopCommand.Execute(null);
            await stale.Load();
            check("P7 §4 Stop wins over a late rejection", stale.View.Status == Texts.Get("CheckerStopped") && stale.View.Tabs.Count == 0);
            using var changed = new Site(Reply(complex, 400));
            changed.OnRequest = () => changed.View.League = () => "Other";
            await changed.Load();
            check("P7 §4 Changing league wins over a late rejection", changed.View.Status == Texts.Get("CheckerReload") &&
                changed.View.Tabs.Count == 0 && changed.Requests.Count == 1);
            using var item = new Site(Reply(complex, 400));
            bool rejected = false;
            try
            {
                await item.Trade.QuoteAsync(new PriceBook("Test League"), "Sample#71",
                    new JsonObject { ["baseType"] = "Ring", ["rarity"] = "Rare" }, 10, default);
            }
            catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.BadRequest) { rejected = true; }
            check("P7 §3 An item still gets the original HTTP 400", rejected && item.Requests.Count == 1);
        }
        finally
        {
            Texts.Language = before;
        }
    }

    private static Func<HttpResponseMessage> Reply(string body, int status = 200) =>
        () => new HttpResponseMessage((HttpStatusCode)status) { Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body))) };

    private sealed class Site : IDisposable
    {
        private readonly Func<HttpResponseMessage>[] replies;
        public List<string> Requests { get; } = [];
        public CheckerViewModel View { get; } = new(new CheckerSettingsViewModel(new CheckerSettings()));
        public TradeClient Trade { get; }
        private readonly TradeBoundaryTests.Folder folder = new();
        public Action? OnRequest { get; set; }
        public long Bytes { get; private set; }

        public Site(params Func<HttpResponseMessage>[] replies)
        {
            this.replies = replies;
            Trade = new TradeClient(() => null, handler: new Handler(this)) { Journal = folder.Journal };
            View.Account = "  Sample#71  ";
            View.League = () => "Test League";
            View.Discover = (league, owner, token) => Trade.TabsAsync(league, owner, token, View.LimitAsync);
            View.Evaluate = (_, _, _, _, _) => throw new InvalidOperationException();
        }

        public Task Load() => View.LoadCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(2));

        private async Task<HttpResponseMessage> Send(HttpRequestMessage request, CancellationToken token)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(token);
            Requests.Add($"{request.Method} {request.RequestUri!.PathAndQuery} {body}");
            if (request.Headers.Authorization != null || request.Headers.Contains("Cookie"))
                throw new InvalidOperationException();
            OnRequest?.Invoke();
            var response = replies[Requests.Count - 1]();
            response.Headers.Add("X-Rate-Limit-Ip", "100:10:60");
            if (response.Content is StreamContent)
            {
                var stream = await response.Content.ReadAsStreamAsync(CancellationToken.None);
                response.Content = new StreamContent(new Counter(stream, count => Bytes += count));
            }
            return response;
        }

        public void Dispose()
        {
            Trade.Dispose();
            folder.Dispose();
        }

        private sealed class Handler(Site site) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
                site.Send(request, token);
        }
    }

    // Unknown content length, with an observable count of bytes actually read.
    private sealed class Counter(Stream stream, Action<int> count) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int size)
        {
            int read = stream.Read(buffer, offset, size);
            count(read);
            return read;
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int size) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing)
                stream.Dispose();
            base.Dispose(disposing);
        }
    }
}
