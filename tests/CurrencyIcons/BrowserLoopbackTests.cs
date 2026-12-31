using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Poe2Pricer.App;
using Poe2Pricer.Core.Market;

// Standalone Windows smoke test. Both server and browser use a disposable loopback origin.
internal static class BrowserLoopbackTests
{
    public static int Run(Guid? key = null, bool seed = false)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var frame = new DispatcherFrame();
        var run = Verify(key, seed).WaitAsync(TimeSpan.FromSeconds(55));
        run.ContinueWith(_ => dispatcher.BeginInvoke(() => frame.Continue = false), TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        run.GetAwaiter().GetResult();
        return 0;
    }

    private static async Task Verify(Guid? key, bool seed)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(48));
        var token = limit.Token;
        using var port = new TcpListener(IPAddress.Loopback, 0);
        port.Start();
        var root = new Uri($"http://127.0.0.1:{((IPEndPoint)port.LocalEndpoint).Port}/");
        port.Stop();
        using var server = new HttpListener();
        server.Prefixes.Add(root.AbsoluteUri);
        server.Start();
        var home = key is null ? Directory.CreateTempSubdirectory("p10-local-") :
            Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"p10-local-{key:N}"));
        Console.WriteLine($"loopback fixture {home.Name}");
        var environment = await CoreWebView2Environment.CreateAsync(null, home.FullName,
            new CoreWebView2EnvironmentOptions("--disable-background-networking --disable-component-update --no-proxy-server --host-resolver-rules=\"MAP * ~NOTFOUND, EXCLUDE 127.0.0.1\""));
        using var first = await BrowserChannel.Open(environment);
        async Task Reply(string method, string target, int status, string body, bool connected = true)
        {
            var context = await server.GetContextAsync().WaitAsync(token);
            var request = context.Request;
            Check(request.HttpMethod == method && request.Url!.AbsolutePath == target, "single " + method + " " + target);
            Check((request.Cookies["local-test"] is not null) == connected, "browser session");
            if (method == "POST")
            {
                var text = await new StreamReader(request.InputStream).ReadToEndAsync(token);
                Check(text.Contains("Sample") && request.ContentType?.StartsWith("application/json") == true, "JSON POST");
            }
            var response = context.Response;
            if (!connected)
                response.Headers.Add("Set-Cookie", "local-test=synthetic-secret; HttpOnly; SameSite=Lax; Path=/; Max-Age=600");
            response.StatusCode = status;
            response.Headers.Add("X-Rate-Limit-Account", "80:10:30");
            if (status == 429) response.Headers.Add("Retry-After", "90");
            if (status == 302) response.RedirectLocation = root.AbsoluteUri + "forbidden";
            response.ContentType = "application/json";
            var bytes = Encoding.UTF8.GetBytes(body);
            response.ContentLength64 = bytes.Length;
            await response.OutputStream.WriteAsync(bytes, token);
            response.Close();
        }
        if (key is null || seed)
        {
            var issued = first.Request(new Uri(root, "session"), null, token);
            await Reply("GET", "/session", 200, "{}", false);
            using var issuedResponse = await issued;
            Check(issuedResponse.IsSuccessStatusCode, "local sign-in");
        }
        if (seed) return;
        using var next = await BrowserChannel.Open(environment);
        using var bridge = new Local(next, root);
        using var log = new TradeBoundaryTests.Folder();
        using var client = new TradeClient(() => null, handler: bridge) { Journal = log.Journal };
        var tabs = client.TabsAsync("Standard", "Sample", token);
        var ids = Enumerable.Range(1, 11).Select(i => i.ToString()).ToArray();
        string search = "/api/trade2/search/poe2/Standard";
        await Reply("POST", search, 200, System.Text.Json.JsonSerializer.Serialize(new { id = "k", total = 11, result = ids }));
        foreach (var group in ids.Chunk(10))
        {
            string name = group.Length == 10 ? "One" : "Two";
            var result = group.Select(id => new { id, listing = new { account = new { name = "Sample" }, stash = new { name } }, item = new { x = 1 } });
            await Reply("GET", "/api/trade2/fetch/" + string.Join(",", group), 200, System.Text.Json.JsonSerializer.Serialize(new { result }));
        }
        var found = await tabs;
        Check(found.Tabs.Count == 2 && found.Tabs["One"].Count == 10 && found.Tabs["Two"].Count == 1, "two pages and two tabs");
        var bad = client.TabsAsync("Standard", "Sample", token);
        await Reply("POST", search, 400, """{"error":{"code":2,"message":"Query is too complex."}}""");
        try { await bad; throw new InvalidDataException(); }
        catch (CheckerDiscoveryException rejected) { Check(rejected.Key == "CheckerSearchComplex", "400 explanation"); }
        var paused = client.TabsAsync("Standard", "Sample", token);
        await Reply("POST", search, 429, """{"error":{"code":3}}""");
        try { await paused; throw new InvalidDataException(); }
        catch (TradeNotAskedException) { Check(bridge.Pause == 90, "Retry-After"); }
        var journal = File.ReadAllLines(Path.Combine(log.Path, "trade-requests.log"));
        Check(journal.Length == 10 && journal.Any(l => l.Contains("Query is too complex.")) &&
            !journal.Any(l => l.Contains("synthetic-secret") || l.Contains("Sample")), "five pairs, no secrets");
        var redirect = next.Request(new Uri(root, "redirect"), null, token);
        await Reply("GET", "/redirect", 302, "{}");
        try { using var denied = await redirect; Check((int)denied.StatusCode == 302, "redirect denied"); }
        catch (HttpRequestException) { Check(true, "redirect stopped"); }
        await next.Clear();
        var cleared = next.Request(new Uri(root, "after"), null, token);
        await Reply("GET", "/after", 200, "{}", false);
        using var final = await cleared;
        Check(final.IsSuccessStatusCode, "session cleared and no extra network");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var cancel = next.Request(new Uri(root, "cancel"), null, stop.Token);
        var waiting = await server.GetContextAsync().WaitAsync(token);
        stop.Cancel();
        try { using var unexpected = await cancel; Check(false, "cancel"); }
        catch (OperationCanceledException) { Check(waiting.Request.Url!.AbsolutePath == "/cancel", "Stop while awaiting headers"); }
        waiting.Response.Abort();
        await next.Clear();
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidDataException("P10 §4 " + label);
        Console.WriteLine("PASS P10 §4 " + label);
    }

    private sealed class Local(BrowserChannel channel, Uri origin) : HttpMessageHandler
    {
        public double? Pause;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var response = await channel.Request(new Uri(origin, request.RequestUri!.PathAndQuery),
                request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(token), token);
            Pause = response.Headers.RetryAfter?.Delta?.TotalSeconds;
            return response;
        }
    }
}
