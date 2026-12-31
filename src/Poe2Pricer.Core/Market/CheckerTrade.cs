using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Poe2Pricer.Core.Market;

// A discovery snapshot is local to one account and league. No listing is written to disk.
public sealed record CheckerTabs(string Owner, string League, IReadOnlyDictionary<string, List<JsonObject>> Tabs, bool Partial);

// Only a safe, local resource key crosses the discovery boundary.
public sealed class CheckerDiscoveryException(string key, HttpStatusCode? status = null)
    : HttpRequestException(Texts.English(key), null, status)
{
    public string Key { get; } = key;
}

// One allowance belongs to a user command, spanning all items, queries and pages.
public sealed class TradeRetries
{
    internal const int Maximum = 2;
    private int remaining = Maximum;

    internal void Reserve(TimeSpan delay)
    {
        if (remaining == 0)
            throw new TradeNotAskedException(Texts.Get("CheckerExhausted", Math.Max(1, Math.Ceiling(delay.TotalSeconds))));
        remaining--;
    }
}

// Raw listings for the checker use the existing client, concurrency gate and rate-limit state.
public sealed partial class TradeClient
{
    public async Task<CheckerTabs> TabsAsync(string league, string owner, CancellationToken token,
        Func<TimeSpan, CancellationToken, Task>? wait = null, TradeRetries? retries = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        owner = owner.Trim();
        var (entries, partial) = await ListingsAsync(league, CheckerGrid.Query(owner), token, wait, retries ?? new(), TradeSource.FindTabs);
        var tabs = entries.Where(l => l["listing"]?["account"]?["name"]?.ToString().Equals(owner, StringComparison.OrdinalIgnoreCase) == true
                && l["listing"]?["stash"]?["name"]?.ToString() is { Length: > 0 } && l["item"] is JsonObject)
            .GroupBy(l => l["listing"]!["stash"]!["name"]!.ToString(), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        return new(owner, league, tabs, partial);
    }

    public async Task<CheckerQuote> QuoteAsync(PriceBook book, string owner, JsonObject item, decimal tolerance, CancellationToken token,
        Func<TimeSpan, CancellationToken, Task>? wait = null, TradeRetries? retries = null)
    {
        retries ??= new();
        var match = new CheckerMatch(item, tolerance);
        var rates = new CheckerRates(book.ExaltedPerDivine, book.ChaosPerDivine);
        var quote = rates.Estimate(owner, []);
        foreach (bool wider in new[] { false, true })
        {
            if (match.Query(wider) is not { } query)
                break;
            bool Enough(List<JsonObject> entries)
            {
                var offers = Offers(entries, match, wider);
                quote = wider ? rates.Estimate(owner, [], () => offers) : rates.Estimate(owner, offers);
                return quote.Sellers == 5;
            }
            await ListingsAsync(book.League, query, token, wait, retries, wider ? TradeSource.Wider : TradeSource.Exact, Enough);
            if (quote.Sellers > 0)
                break;
        }
        return quote;
    }

    private static IEnumerable<CheckerOffer> Offers(List<JsonObject> entries, CheckerMatch match, bool wider)
    {
        foreach (var entry in entries)
        {
            if (entry["listing"] is not JsonObject listing || listing["account"]?["name"]?.ToString() is not { } seller ||
                entry["item"] is not JsonObject item || !match.Accepts(item, wider) ||
                listing["price"] is not JsonObject price || price["amount"] is not JsonValue amount || !amount.TryGetValue<decimal>(out var value))
                continue;
            string unit = price["currency"]?.ToString() switch { "exalted" => "ex", "divine" => "div", "chaos" => "chaos", _ => "" };
            // Only a securable search reaches this method. The user's ordinary stash never does.
            yield return new(seller, value, unit, true);
        }
    }

    private async Task<(List<JsonObject> Entries, bool Partial)> ListingsAsync(string league, JsonObject query, CancellationToken token,
        Func<TimeSpan, CancellationToken, Task>? wait, TradeRetries retries, TradeSource source, Func<List<JsonObject>, bool>? enough = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(league);
        HttpRequestMessage Search() => new(HttpMethod.Post, $"/api/trade2/search/poe2/{Uri.EscapeDataString(league)}")
        {
            Content = JsonContent.Create(query),
        };
        var result = await ListingsAsync(Search, search, wait, retries, source, token);
        string key = Uri.EscapeDataString(result["id"]?.ToString() ?? "");
        bool discovery = source == TradeSource.FindTabs;
        var ids = Identifiers(result, discovery);
        var entries = new List<JsonObject>();
        foreach (var page in ids.Chunk(Listings))
        {
            HttpRequestMessage Fetch() => new(HttpMethod.Get, $"/api/trade2/fetch/{string.Join(",", page)}?query={key}&realm=poe2");
            var data = await ListingsAsync(Fetch, fetch, wait, retries, source, token);
            if (discovery && data["result"] is not JsonArray)
                throw new CheckerDiscoveryException("CheckerFetchInvalid");
            entries.AddRange(data["result"]?.AsArray().OfType<JsonObject>() ?? throw new InvalidDataException("Trade returned no listings"));
            if (enough?.Invoke(entries) == true)
                break;
        }
        return (entries, entries.Count < ids.Length || result["total"]?.GetValue<int>() > ids.Length);
    }

    private static string[] Identifiers(JsonObject result, bool discovery)
    {
        if (discovery && (result["result"] is not JsonArray ids ||
            ids.Any(id => id is not JsonValue value || !value.TryGetValue<string>(out _)) ||
            result["total"] is { } total && (total is not JsonValue count || !count.TryGetValue<int>(out _))))
            throw new CheckerDiscoveryException("CheckerSearchInvalid");
        return result["result"]?.AsArray().Select(id => Uri.EscapeDataString(id!.GetValue<string>())).Distinct().ToArray()
            ?? throw new InvalidDataException("Trade search returned no result list");
    }

    // Retry just this page or search. The overlay shares the request gate and must be
    // free to use it while the checker counts down, even for short local waits.
    private async Task<JsonObject> ListingsAsync(Func<HttpRequestMessage> create, RateLimit limit,
        Func<TimeSpan, CancellationToken, Task>? wait, TradeRetries retries, TradeSource source, CancellationToken token)
    {
        bool discovery = source == TradeSource.FindTabs;
        bool searching = limit == search;
        int attempt = 0;
        while (true)
        {
            TradeAnswer delay;
            await one.WaitAsync(token);
            try
            {
                if (clock.GetUtcNow() < downUntil)
                    throw new TradeNotAskedException(new TradeAnswer(null, NotAsked.Unreachable, downUntil - clock.GetUtcNow(), downWhy).Reason());
                if (blockedUntil > clock.GetUtcNow())
                    delay = new(null, NotAsked.Limit, blockedUntil - clock.GetUtcNow());
                else if (await limit.WaitAsync(clock, wait is null ? MaxWait : TimeSpan.Zero, token) is { } pause)
                    delay = new(null, NotAsked.Limit, pause);
                else
                {
                    using var request = create();
                    using var timeout = discovery ? CancellationTokenSource.CreateLinkedTokenSource(token) : null;
                    timeout?.CancelAfter(client.Timeout);
                    var current = timeout?.Token ?? token;
                    using var response = await SendAsync(request, source, limit, ++attempt, token);
                    if (response.StatusCode != HttpStatusCode.TooManyRequests)
                    {
                        response.EnsureSuccessStatusCode();
                        return await response.Content.ReadFromJsonAsync<JsonObject>(current)
                            ?? throw new InvalidDataException("Trade returned an empty response");
                    }
                    delay = new(null, NotAsked.Refused, blockedUntil - clock.GetUtcNow());
                }
            }
            catch (Exception) when (discovery && token.IsCancellationRequested)
            {
                throw new OperationCanceledException(token);
            }
            catch (Exception e) when (discovery && e is not (CheckerDiscoveryException or TradeNotAskedException) &&
                (IsFault(e) || e is OperationCanceledException or TimeoutException))
            {
                var key = e switch
                {
                    OperationCanceledException or TimeoutException => searching ? "CheckerSearchTimeout" : "CheckerFetchTimeout",
                    HttpRequestException { StatusCode: null } or IOException => searching ? "CheckerSearchNetwork" : "CheckerFetchNetwork",
                    _ => searching ? "CheckerSearchInvalid" : "CheckerFetchInvalid"
                };
                throw new CheckerDiscoveryException(key);
            }
            finally
            {
                one.Release();
            }
            if (wait is null)
                throw new TradeNotAskedException(delay.Reason());
            if (delay.Why == NotAsked.Refused)
                retries.Reserve(delay.RetryIn);
            await wait(delay.RetryIn, token);
        }
    }

    private static bool Complex(TradeReply? reply)
    {
        if (reply is not { Partial: false })
            return false;
        try
        {
            using var document = JsonDocument.Parse(reply.Bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var error = document.RootElement.GetProperty("error");
            return error.GetProperty("code").TryGetInt32(out int code) && code == 2 &&
                error.GetProperty("message").GetString()?.StartsWith("Query is too complex.", StringComparison.Ordinal) == true;
        }
        catch (Exception e) when (IsFault(e) || e is NotSupportedException)
        {
            return false;
        }
    }
}
