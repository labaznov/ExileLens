using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using Poe2Pricer.Core.Market;

// Read the actual paired records after the client consumes an isolated response.
internal static class TradeReplyTests
{
    public static async Task Run(Action<string, bool> check)
    {
        const string message = "Query is too complex. Please reduce the amount of filters used. Logging in will increase this limit.";
        string body = "{\"error\":{\"code\":2,\"message\":\"" + message + "\"}}";
        var denied = await Read(400, body);
        check("P9 §1 A short Trade rejection keeps its code and complete explanation",
            denied.Contains("status=400 ") && denied.EndsWith("response=" + body, StringComparison.Ordinal));
        var empty = await Read(400, "");
        check("P9 §1 An empty rejection is explicit", empty.EndsWith("response=<empty>", StringComparison.Ordinal));
        var large = await Read(400, "{\"error\":{\"code\":2,\"message\":\"" + new string('Я', 3500) + "\"}}");
        check("P9 §§1–2 A long response ends at a valid UTF-8 boundary",
            large.Contains("truncated=true response=") && large.Contains("ЯЯЯ") && !large.Contains('�') &&
            Encoding.UTF8.GetByteCount(large.Split("response=")[^1]) <= 1024);
        var secret = await Read(400, """{"error":{"code":2,"message":"Bad Sample#71 https://private.test/?token=secret\nfake=1 Bearer hidden"},"cookie":"danger"}""");
        check("P9 §2 A message cannot leak accounts, links, credentials or new lines",
            secret.Contains("response=") && secret.Contains("Bad") && !new[] { "Sample", "private", "secret", "hidden", "danger", "\n" }.Any(secret.Contains));
        var success = await Read(200, """{"id":"private","total":0,"result":[]}""");
        var credentials = await Read(403, """{"error":{"code":3,"message":"Denied. Authorization: Bearer TokenMarker Cookie: id=Sensitive; key=Danger"}}""");
        check("P9 §2 A multi-part credential cannot leave a token behind", credentials.Contains("Denied.") &&
            !new[] { "TokenMarker", "Sensitive", "Danger" }.Any(credentials.Contains));
        check("P9 §§1–3 Success still parses with its total, without query identifiers",
            success.Contains("response=") && success.Contains("\"total\":0") && !success.Contains("private"));
        var fetch = await Read(200, """{"result":[{"listing":{"account":{"name":"Hidden"},"stash":{"name":"Test"}},"item":{"id":"Hidden"}}]}""", true);
        check("P9 §§2–3 A listing page remains usable without exposing the seller, stash or item",
            fetch.Contains("step=Fetch") && fetch.Contains("response=") && fetch.Contains("result") &&
            !fetch.Contains("Hidden") && !fetch.Contains("Test"));
        var refusal = await Read(429, """{"error":{"code":3,"message":"Rate limit exceeded"}}""");
        check("P9 §3 A ready rate limit body is recorded without retry", refusal.Contains("response=") &&
            refusal.Contains("Rate limit exceeded") && refusal.Contains("status=429"));
        var text = await Read(502, "Bad gateway\r\nService temporarily unavailable");
        check("P9 §1 Plain error text stays on one line", text.Contains("response=") && text.Contains("Bad gateway") &&
            text.Contains("Service temporarily unavailable"));
    }

    private static async Task<string> Read(int status, string body, bool page = false)
    {
        using var folder = new TradeBoundaryTests.Folder();
        var site = new Site(status, body, page);
        using var client = new TradeClient(() => null, handler: site) { Journal = folder.Journal };
        try
        {
            var tabs = await client.TabsAsync("Fixture", "Hidden", default);
            if (status != 200 || page && !tabs.Tabs.ContainsKey("Test"))
                return "bad result";
        }
        catch (CheckerDiscoveryException error) when (status >= 400 && (status != 400 ||
            error.Key == (body.Contains("Query is too complex.") ? "CheckerSearchComplex" : "CheckerSearchRejected"))) { }
        catch (TradeNotAskedException) when (status == 429) { }
        var lines = File.ReadAllLines(Path.Combine(folder.Path, "trade-requests.log"));
        return lines.Length == (page ? 4 : 2) && site.Calls * 2 == lines.Length ? lines[^1] : "unexpected dispatch";
    }

    private sealed class Site(int status, string body, bool page) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string value = ++Calls == 1 && page ? """{"id":"q","result":["lot"],"total":1}""" : body;
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(value) });
        }
    }
}
