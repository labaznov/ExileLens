using System.Text.Json;
using System.Text.Json.Nodes;

namespace Poe2Pricer.Core.Market;

// One serial checker writes only the final median, never a listing or account name.
public sealed class CheckerCache
{
    private sealed record Entry(DateTimeOffset At, decimal Divine, int Sellers, bool Expanded);

    private readonly Dictionary<string, Entry> entries = [];
    private readonly string? file;
    private readonly TimeProvider clock;

    public CheckerCache(string? file, TimeProvider clock)
    {
        this.file = file;
        this.clock = clock;
        if (file is null || !File.Exists(file))
            return;
        try
        {
            var now = clock.GetUtcNow();
            var saved = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(file));
            if (saved is not null)
                foreach (var (key, entry) in saved)
                    if (entry is { Divine: > 0, Sellers: >= 1 and <= 5 } && Fresh(entry.At, now)
                        && key.Length == 64 && key.All(char.IsAsciiHexDigit))
                        entries[key] = entry;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
    }

    internal static bool Fresh(DateTimeOffset at, DateTimeOffset now) =>
        at <= now && now - at < TimeSpan.FromMinutes(15);

    public CheckerQuote? Find(PriceBook book, string owner, JsonObject item, decimal tolerance)
    {
        var key = new CheckerMatch(item, tolerance).Key(book.League, owner);
        if (!entries.TryGetValue(key, out var entry) || !Fresh(entry.At, clock.GetUtcNow()))
            return null;
        return new CheckerQuote(new(book.ExaltedPerDivine, book.ChaosPerDivine), entry.Divine, entry.Sellers, entry.Expanded)
        {
            Source = CheckerSource.Cache,
        };
    }

    public void Save(string league, string owner, JsonObject item, decimal tolerance, CheckerQuote quote)
    {
        if (quote is not { Source: CheckerSource.Ange, Divine: > 0, Sellers: >= 1 and <= 5 })
            return;
        var now = clock.GetUtcNow();
        foreach (var old in entries.Where(p => !Fresh(p.Value.At, now)).Select(p => p.Key).ToArray())
            entries.Remove(old);
        entries[new CheckerMatch(item, tolerance).Key(league, owner)] =
            new(now, quote.Divine.Value, quote.Sellers, quote.Expanded);
        if (file is null)
            return;
        string part = $"{file}.{Guid.NewGuid():N}.part";
        try
        {
            File.WriteAllText(part, JsonSerializer.Serialize(entries));
            File.Move(part, file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The quote is still valid for this session.
            try { File.Delete(part); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }
}
