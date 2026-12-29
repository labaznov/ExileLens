using System.Text.Json.Nodes;
using Poe2Pricer.Core.Market;

// Matching conditions must be independent of the price listed by the owner.
internal static class CheckerMatchTests
{
    public static void Run(Action<string, bool> check)
    {
        JsonObject Gear(string rarity, string name, string kind = "Ruby Ring") => new()
        {
            ["rarity"] = rarity, ["name"] = name, ["baseType"] = kind, ["ilvl"] = 81,
            ["properties"] = new JsonArray(new JsonObject { ["name"] = "Ring", ["type"] = 109 }),
            ["explicitMods"] = new JsonArray(
                new JsonObject { ["hash"] = "stat.explicit.stat_1", ["description"] = "+37 to maximum Life" },
                new JsonObject { ["hash"] = "stat.explicit.stat_2", ["description"] = "+2 to Level of all Skills" }),
            ["sockets"] = new JsonArray(new JsonObject()),
        };
        var ring = new CheckerMatch(Gear("Rare", "Lost Song"), 10);
        var exact = ring.Query(false)!["query"]!;
        var broad = ring.Query(true)!["query"]!;
        check("P1 §6 Comparable searches use instant buyout even on an ordinary stash",
            exact["status"]!["option"]!.ToString() == TradeClient.InstantBuyout);
        check("P1 §8 Rare searches use the base and not the rolled name", exact["type"]?.ToString() == "Ruby Ring" && exact["name"] is null);
        check("P1 §8 A broader search keeps the mods and the equipment kind", broad["type"] is null
            && broad["filters"]?["type_filters"]?["filters"]?["category"]?["option"]?.ToString() == "accessory.ring"
            && JsonNode.DeepEquals(exact["stats"], broad["stats"]));
        decimal? Minimum(JsonNode node, string id) => node["stats"]?[0]?["filters"]?.AsArray()
            .FirstOrDefault(f => f?["id"]?.ToString() == id)?["value"]?["min"]?.GetValue<decimal>();
        check("P1 §10 A ten percent tolerance on 37 demands at least 34", Minimum(exact, "explicit.stat_1") == 34);
        check("P1 §10 The tolerance changes ordinary minima but never skill levels",
            Minimum(new CheckerMatch(Gear("Rare", "Lost Song"), 50).Query(false)!["query"]!, "explicit.stat_1") == 19
            && Minimum(new CheckerMatch(Gear("Rare", "Lost Song"), 50).Query(false)!["query"]!, "explicit.stat_2") == 2);
        var fewer = Gear("Rare", "Other");
        fewer["sockets"] = new JsonArray();
        check("P1 §10 A lower socket count is rejected", !ring.Accepts(fewer, false));
        JsonObject Gem(int level, int quality, int sockets, bool corrupted = false) => new()
        {
            ["typeLine"] = "Example Gem", ["frameType"] = 4, ["corrupted"] = corrupted,
            ["properties"] = new JsonArray(
                new JsonObject { ["name"] = "Level", ["values"] = new JsonArray(new JsonArray($"{level} (Max)", 0)) },
                new JsonObject { ["name"] = "[Quality]", ["values"] = new JsonArray(new JsonArray($"+{quality}%", 1)) }),
            ["sockets"] = new JsonArray(Enumerable.Range(0, sockets).Select(_ => new JsonObject()).ToArray()),
        };
        var gem = new CheckerMatch(Gem(19, 17, 3), 10);
        var filters = gem.Query(false)!["query"]!["filters"]!;
        check("P1 §14 Gem searches constrain both level bounds and quality",
            filters["misc_filters"]?["filters"]?["gem_level"]?["min"]?.ToString() == "19"
            && filters["misc_filters"]?["filters"]?["gem_level"]?["max"]?.ToString() == "19"
            && filters["type_filters"]?["filters"]?["quality"]?["min"]?.ToString() == "17");
        check("P1 §14 A higher quality and more sockets are acceptable", gem.Accepts(Gem(19, 20, 4), false));
        check("P1 §14 Another level is not a comparable", !gem.Accepts(Gem(20, 20, 4), false));
        check("P1 §14 Lower quality is not a comparable", !gem.Accepts(Gem(19, 16, 4), false));
        check("P1 §14 Fewer gem sockets are not a comparable", !gem.Accepts(Gem(19, 20, 2), false));
        check("P1 §14 Different corruption cannot match", !gem.Accepts(Gem(19, 20, 4, true), false));
        var plain = new CheckerMatch(Gear("Normal", ""), 10);
        var cheaper = Gear("Normal", "");
        cheaper["ilvl"] = 80;
        check("P1 §15 A crafting base requires the source item level or higher", !plain.Accepts(cheaper, false)
            && plain.Query(false)!["query"]?["filters"]?["misc_filters"]?["filters"]?["ilvl"]?["min"]?.ToString() == "81");
        check("P1 §15 Magic and plain bases cannot mix", !plain.Accepts(Gear("Magic", ""), false));
        var unique = new CheckerMatch(Gear("Unique", "Example"), 10);
        var loose = unique.Query(true)!["query"]!;
        check("P1 §11 A widened unique keeps the name and variant but drops rolls",
            loose["name"]?.ToString() == "Example" && loose["type"]?.ToString() == "Ruby Ring" && loose["stats"] is null);
        check("P1 §11 Another unique or base is never a substitute",
            !unique.Accepts(Gear("Unique", "Other"), true) && !unique.Accepts(Gear("Unique", "Example", "Gold Ring"), true));
    }
}
