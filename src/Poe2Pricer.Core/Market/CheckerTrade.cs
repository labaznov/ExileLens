using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Poe2Pricer.Core.Market;

// A discovery snapshot is local to one account and league. No listing is written to disk.
public sealed record CheckerTabs(string Owner, string League, IReadOnlyDictionary<string, List<JsonObject>> Tabs, bool Partial);

// Raw listings for the checker use the existing client, concurrency gate and rate-limit state.
public sealed partial class TradeClient
{
    public async Task<CheckerTabs> TabsAsync(string league, string owner, CancellationToken token,
        Func<TimeSpan, CancellationToken, Task>? wait = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        owner = owner.Trim();
        var (entries, partial) = await ListingsAsync(league, CheckerGrid.Query(owner), token, wait);
        var tabs = entries.Where(l => l["listing"]?["account"]?["name"]?.ToString().Equals(owner, StringComparison.OrdinalIgnoreCase) == true
                && l["listing"]?["stash"]?["name"]?.ToString() is { Length: > 0 } && l["item"] is JsonObject)
            .GroupBy(l => l["listing"]!["stash"]!["name"]!.ToString(), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        return new(owner, league, tabs, partial);
    }

    public async Task<CheckerQuote> QuoteAsync(PriceBook book, string owner, JsonObject item, decimal tolerance, CancellationToken token,
        Func<TimeSpan, CancellationToken, Task>? wait = null)
    {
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
            await ListingsAsync(book.League, query, token, wait, Enough);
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
        Func<TimeSpan, CancellationToken, Task>? wait, Func<List<JsonObject>, bool>? enough = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(league);
        HttpRequestMessage Search() => new(HttpMethod.Post, $"/api/trade2/search/poe2/{Uri.EscapeDataString(league)}")
        {
            Content = JsonContent.Create(query),
        };
        var result = await ListingsAsync(Search, search, wait, token);
        string key = Uri.EscapeDataString(result["id"]?.ToString() ?? "");
        var ids = result["result"]?.AsArray().Select(id => Uri.EscapeDataString(id!.GetValue<string>())).Distinct().ToArray()
            ?? throw new InvalidDataException("Trade search returned no result list");
        var entries = new List<JsonObject>();
        foreach (var page in ids.Chunk(Listings))
        {
            HttpRequestMessage Fetch() => new(HttpMethod.Get, $"/api/trade2/fetch/{string.Join(",", page)}?query={key}&realm=poe2");
            var data = await ListingsAsync(Fetch, fetch, wait, token);
            entries.AddRange(data["result"]?.AsArray().OfType<JsonObject>() ?? throw new InvalidDataException("Trade returned no listings"));
            if (enough?.Invoke(entries) == true)
                break;
        }
        return (entries, entries.Count < ids.Length || result["total"]?.GetValue<int>() > ids.Length);
    }

    // Retry just this page or search. The overlay shares the request gate and must be
    // free to use it while the checker counts down, even for short local waits.
    private async Task<JsonObject> ListingsAsync(Func<HttpRequestMessage> create, RateLimit limit,
        Func<TimeSpan, CancellationToken, Task>? wait, CancellationToken token)
    {
        while (true)
        {
            TradeAnswer delay;
            await one.WaitAsync(token);
            try
            {
                if (clock.GetUtcNow() < downUntil)
                    throw new TradeNotAskedException(new TradeAnswer(null, NotAsked.Unreachable, downUntil - clock.GetUtcNow(), downWhy).Reason());
                if (await limit.WaitAsync(clock, wait is null ? MaxWait : TimeSpan.Zero, token) is { } pause)
                    delay = new(null, NotAsked.Limit, pause);
                else
                {
                    using var request = create();
                    using var response = await client.SendAsync(request, token);
                    limit.Learn(response.Headers, clock);
                    if (response.StatusCode != HttpStatusCode.TooManyRequests)
                    {
                        response.EnsureSuccessStatusCode();
                        return await response.Content.ReadFromJsonAsync<JsonObject>(token)
                            ?? throw new InvalidDataException("Trade returned an empty response");
                    }
                    delay = new(null, NotAsked.Refused, limit.Blocked(clock, wait is null ? null : TimeSpan.FromMinutes(1)));
                }
            }
            finally
            {
                one.Release();
            }
            if (wait is null)
                throw new TradeNotAskedException(delay.Reason());
            await wait(delay.RetryIn, token);
        }
    }
}
