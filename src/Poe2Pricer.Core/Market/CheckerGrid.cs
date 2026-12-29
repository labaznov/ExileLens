using System.Text.Json.Nodes;

namespace Poe2Pricer.Core.Market;

// Only the item itself is carried forward. The listing's asking price is never an estimate.
public sealed record CheckerItem(int X, int Y, int Width, int Height, JsonObject Item)
{
    public string Icon => Item["icon"]?.ToString() ?? "";
    public string Type => (Item["baseType"] ?? Item["typeLine"])?.ToString() ?? "";
    public string Name => string.Join(" ", new[] { Item["name"]?.ToString(), Type }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

// The trade site filters by account. The exact tab, coordinates and exchange exclusions are local.
public sealed class CheckerGrid
{
    private readonly HashSet<string> excluded = new(StringComparer.OrdinalIgnoreCase);
    public string Owner { get; }
    public string Tab { get; }
    public int Size { get; }

    public CheckerGrid(string owner, string tab, int size, IEnumerable<string> exchange)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(tab);
        Owner = owner.Trim();
        Tab = tab;
        Size = size is 12 or 24 ? size : throw new ArgumentOutOfRangeException(nameof(size));
        foreach (var name in exchange)
        {
            excluded.Add(name);
            foreach (var tag in new[] { " (Level ", " (Tier " })
                if (name.IndexOf(tag, StringComparison.Ordinal) is > 0 and var at)
                    excluded.Add(name[..at]);
        }
    }

    public static JsonObject Query(string owner) => new()
    {
        ["query"] = new JsonObject
        {
            ["status"] = new JsonObject { ["option"] = "online" },
            ["filters"] = new JsonObject
            {
                ["trade_filters"] = new JsonObject
                {
                    ["filters"] = new JsonObject { ["account"] = new JsonObject { ["input"] = owner } },
                },
            },
        },
        ["sort"] = new JsonObject { ["indexed"] = "desc" },
    };

    public IReadOnlyList<CheckerItem> Read(IEnumerable<JsonObject> listings)
    {
        var items = new List<CheckerItem>();
        foreach (var entry in listings)
        {
            if (entry["listing"] is not JsonObject listing || listing["account"] is not JsonObject account
                || !Owner.Equals(account["name"]?.ToString(), StringComparison.OrdinalIgnoreCase)
                || listing["stash"] is not JsonObject stash || stash["name"]?.ToString() != Tab
                || entry["item"] is not JsonObject item || Exchange(item))
                continue;
            int x = Number(stash["x"]), y = Number(stash["y"]), w = Number(item["w"]), h = Number(item["h"]);
            if (x < 0 || y < 0 || w < 1 || h < 1 || x > Size - w || y > Size - h)
                continue;
            if (items.Any(i => i.X < x + w && x < i.X + i.Width && i.Y < y + h && y < i.Y + i.Height))
                continue;
            items.Add(new(x, y, w, h, item));
        }
        return items;
    }

    private bool Exchange(JsonObject item) => new[] { "name", "baseType", "typeLine" }
        .Any(key => item[key]?.ToString() is { Length: > 0 } name && excluded.Contains(name));

    private static int Number(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<int>(out int result) ? result : -1;
}
