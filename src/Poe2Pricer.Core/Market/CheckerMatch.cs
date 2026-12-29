using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Poe2Pricer.Core.Market;

// The same item constraints apply to a search and to offers returned by the site.
public sealed partial class CheckerMatch(JsonObject item, decimal tolerance)
{
    private readonly string type = Base(item);
    private readonly string rarity = Rarity(item);
    private readonly string name = item["name"]?.ToString() ?? "";
    private readonly string kind = Kind(item);
    private readonly int sockets = Sockets(item);
    private readonly bool corrupted = Corrupted(item);
    private readonly bool gem = item["frameType"]?.ToString() == "4";
    private readonly int level = Property(item, "Level");
    private readonly int quality = Property(item, "Quality");
    private readonly int ilvl = item["ilvl"]?.GetValue<int>() ?? 0;

    private static int Property(JsonObject obj, string name)
    {
        var line = (obj["properties"] as JsonArray)?.FirstOrDefault(p => p?["name"]?.ToString().Trim('[', ']') == name);
        string text = line?["values"]?[0]?[0]?.ToString() ?? "";
        return int.TryParse(Digits().Match(text).Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0;
    }

    private static string Base(JsonObject obj) => (obj["baseType"] ?? obj["typeLine"])?.ToString() ?? "";
    private static string Rarity(JsonObject obj) => obj["rarity"]?.ToString().ToLowerInvariant() ?? "";
    private static int Sockets(JsonObject obj) => (obj["sockets"] as JsonArray)?.Count ?? 0;
    private static bool Corrupted(JsonObject obj) => obj["corrupted"]?.GetValue<bool>() == true;
    private static string Kind(JsonObject obj) =>
        (obj["properties"] as JsonArray)?.FirstOrDefault(p => p?["type"]?.ToString() == "109")?["name"]?.ToString().Trim('[', ']') ?? "";

    // Include local acceptance rules as well as both server queries. The digest never
    // includes listing ids, positions or asking prices and is the only key saved to disk.
    public string Key(string league, string owner) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            league, owner = owner.Trim().ToUpperInvariant(), tolerance, rarity, sockets, gem,
            variant = item["variant"]?.ToString(), exact = Query(false), wider = Query(true),
        })));

    public JsonObject? Query(bool wider)
    {
        bool rare = rarity == "rare";
        bool unique = rarity == "unique";
        if (type.Length == 0 || unique && name.Length == 0 || wider && !rare && !unique)
            return null;
        var mods = (rare || unique && !wider) ? Mods().ToArray() : [];
        if (wider && (rare && (Category(kind) is null || mods.Length == 0) || unique && !Mods().Any()))
            return null;
        var types = new JsonObject();
        if (rarity is "normal" or "magic" or "rare" or "unique")
            types["rarity"] = Option(rarity);
        if (rare && wider)
            types["category"] = Option(Category(kind)!);
        var misc = new JsonObject { ["corrupted"] = Option(corrupted ? "true" : "false") };
        if (gem)
        {
            if (level > 0)
                misc["gem_level"] = new JsonObject { ["min"] = level, ["max"] = level };
            if (quality > 0)
                types["quality"] = new JsonObject { ["min"] = quality };
        }
        if (rarity == "normal" && ilvl > 0)
            misc["ilvl"] = new JsonObject { ["min"] = ilvl };
        var filters = new JsonObject
        {
            ["type_filters"] = new JsonObject { ["filters"] = types },
            ["misc_filters"] = new JsonObject { ["filters"] = misc },
        };
        var request = TradeEnvelope.Build(filters, wider && rare ? null : type, [], []);
        var query = request["query"]!;
        if (unique)
            query["name"] = name;
        if (mods.Length != 0)
            query["stats"] = new JsonArray(new JsonObject { ["type"] = "and", ["filters"] = new JsonArray(mods) });
        return request;
    }

    public bool Accepts(JsonObject other, bool wider)
    {
        if (Rarity(other) != rarity || Corrupted(other) != corrupted || Sockets(other) < sockets)
            return false;
        if (gem && (other["frameType"]?.ToString() != "4" || Property(other, "Level") != level || Property(other, "Quality") < quality))
            return false;
        if (rarity == "normal" && (other["ilvl"]?.GetValue<int>() ?? 0) < ilvl)
            return false;
        if (rarity == "rare" && wider)
            return kind.Length > 0 && Kind(other) == kind;
        if (Base(other) != type)
            return false;
        return rarity != "unique" || other["name"]?.ToString() == name && other["variant"]?.ToString() == item["variant"]?.ToString();
    }

    private static JsonObject Option(string value) => new() { ["option"] = value };

    private static string? Category(string kind) => kind switch
    {
        "Ring" or "Amulet" or "Belt" => "accessory." + kind.ToLowerInvariant(),
        "Helmet" or "Gloves" or "Boots" or "Shield" or "Buckler" or "Quiver" => "armour." + kind.ToLowerInvariant(),
        "Body Armour" => "armour.chest",
        "Bow" or "Crossbow" or "Spear" or "Wand" or "Staff" or "Quarterstaff" or "Sceptre" => "weapon." + kind.ToLowerInvariant(),
        "One Hand Sword" => "weapon.onesword",
        "Two Hand Sword" => "weapon.twosword",
        "One Hand Axe" => "weapon.oneaxe",
        "Two Hand Axe" => "weapon.twoaxe",
        "One Hand Mace" => "weapon.onemace",
        "Two Hand Mace" => "weapon.twomace",
        "Jewel" => "jewel",
        _ => null,
    };

    // Prefer class-defining stats over utility lines and keep the original trade stat IDs.
    private IEnumerable<JsonNode> Mods()
    {
        if (item["explicitMods"] is not JsonArray lines)
            yield break;
        var candidates = lines.OfType<JsonObject>()
            .Select(m => (Id: m["hash"]?.ToString() ?? "", Text: m["description"]?.ToString() ?? ""))
            .Where(m => m.Id.StartsWith("stat.explicit.stat_", StringComparison.Ordinal) && m.Text.Length != 0)
            .OrderByDescending(m => Priority(m.Text)).DistinctBy(m => m.Id).Take(4);
        foreach (var (id, description) in candidates)
        {
            var filter = new JsonObject { ["id"] = id["stat.".Length..] };
            var numbers = Digits().Matches(description).Select(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();
            if (numbers.Length is 1 or 2)
            {
                decimal amount = numbers.Average();
                if (description.Contains("reduced", StringComparison.OrdinalIgnoreCase))
                    amount = -Math.Abs(amount);
                decimal minimum = Skill(description) ? amount : amount - Math.Abs(amount) * tolerance / 100;
                if (numbers.Length == 1 && amount == decimal.Truncate(amount))
                    minimum = decimal.Ceiling(minimum);
                filter["value"] = new JsonObject { ["min"] = minimum };
            }
            yield return filter;
        }
    }

    [GeneratedRegex(@"[+-]?\d+(?:\.\d+)?", RegexOptions.CultureInvariant)]
    private static partial Regex Digits();

    private static bool Skill(string text) => text.Contains("Level", StringComparison.OrdinalIgnoreCase)
        && text.Contains("Skill", StringComparison.OrdinalIgnoreCase);

    private int Priority(string text)
    {
        if (Skill(text))
            return 5;
        bool weapon = Category(kind)?.StartsWith("weapon.", StringComparison.Ordinal) == true;
        string[] main = weapon ? ["Damage", "Speed", "Critical"] : ["Life", "Energy Shield", "Resistance", "Spirit", "Evasion", "Armour"];
        if (main.Any(s => text.Contains(s, StringComparison.OrdinalIgnoreCase)))
            return 4;
        string[] secondary = ["Mana", "Rarity", "Attributes", "Damage", "Strength", "Dexterity", "Intelligence", "Speed", "Critical"];
        return secondary.Any(s => text.Contains(s, StringComparison.OrdinalIgnoreCase)) ? 2 : 1;
    }
}
