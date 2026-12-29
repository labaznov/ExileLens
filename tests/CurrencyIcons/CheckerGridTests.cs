using System.Text.Json.Nodes;
using Poe2Pricer.Core.Market;

// Trade coordinates refer to the top left corner, even for an item spanning many cells.
internal static class CheckerGridTests
{
    public static void Run(Action<string, bool> check)
    {
        JsonObject Lot(int x, int y, string type, int w = 1, int h = 1, string tab = "Check", string owner = "Seller#75") =>
            new()
            {
                ["listing"] = new JsonObject
                {
                    ["account"] = new JsonObject { ["name"] = owner },
                    ["stash"] = new JsonObject { ["name"] = tab, ["x"] = x, ["y"] = y },
                    ["price"] = new JsonObject { ["amount"] = 40, ["currency"] = "divine" },
                },
                ["item"] = new JsonObject
                {
                    ["name"] = "Test", ["typeLine"] = type, ["baseType"] = type, ["w"] = w, ["h"] = h,
                    ["icon"] = "https://web.poecdn.com/image/example.png",
                },
            };
        var grid = new CheckerGrid("seller#75", "Check", 12, ["Chaos Orb", "Uncut Skill Gem (Level 20)", "Waystone (Tier 1)"]);
        var ring = Lot(0, 0, "Gold Ring");
        var large = Lot(0, 8, "Shield", 2, 2);
        var items = grid.Read([ring, large, Lot(2, 8, "Boots", 2, 2)]);
        check("P1 §9 A sparse tab has only the returned positions", items.Count == 3 && items[0] is { X: 0, Y: 0 });
        check("P1 §2 The trading icon and actual two-cell dimensions are preserved",
            items[1] is { X: 0, Y: 8, Width: 2, Height: 2, Icon: "https://web.poecdn.com/image/example.png" });
        check("P1 §1 The account and exact tab must both match",
            grid.Read([Lot(1, 1, "Ring", tab: "check"), Lot(1, 2, "Ring", owner: "Seller#74")]).Count == 0);
        check("P1 §2 Currency Exchange entries do not reach pricing",
            grid.Read([Lot(1, 2, "Chaos Orb"), Lot(1, 3, "Uncut Skill Gem"), Lot(1, 4, "Waystone")]).Count == 0);
        check("P1 §9 Duplicates and stale overlaps cannot cover a large item",
            grid.Read([large, large, Lot(1, 9, "Gold Ring")]).Count == 1);
        check("P1 §9 Missing stash positions never land in the first cell",
            grid.Read([new JsonObject(), Lot(-1, 1, "Ring"), Lot(10, 11, "Shield", 2, 2)]).Count == 0);
        var quad = new CheckerGrid("Seller#75", "Check", 24, []);
        check("P1 §1 The last quad cell is available only in a quad tab",
            quad.Read([Lot(23, 23, "Gold Ring")]).Count == 1 && grid.Read([Lot(23, 23, "Gold Ring")]).Count == 0);
        var query = CheckerGrid.Query(grid.Owner);
        check("P1 §1 An account search uses ordinary trading and no marker price",
            query["query"]?["status"]?["option"]?.ToString() == "online"
            && query["query"]?["filters"]?["trade_filters"]?["filters"]?["account"]?["input"]?.ToString() == "seller#75"
            && query["query"]?["filters"]?["trade_filters"]?["filters"]?["price"] is null);
    }
}
