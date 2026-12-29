using Poe2Pricer.Core.Market;

// Prices here are independent examples, not player data or live network responses.
internal static class CheckerQuoteTests
{
    public static void Run(Action<string, bool> check)
    {
        var rates = new CheckerRates(200, 8);
        var settings = new CheckerSettings();
        CheckerOffer Lot(string account, decimal amount, string unit = "div", bool instant = true) => new(account, amount, unit, instant);
        CheckerQuote Value(params CheckerOffer[] lots) => rates.Estimate("Me#87", lots);
        var five = Value(Lot("C", 5), Lot("A", 9), Lot("C", 4), Lot("B", 1), Lot("D", 1200, "ex"),
            Lot("F", 64, "chaos"), Lot("E", 5), Lot("c", 1), Lot("Me#87", 0.1m), Lot("stranger", 0.2m, instant: false));
        check("P1 §6 Five cheapest distinct sellers use a common unit", five.Divine == 5 && five.Sellers == 5);
        check("P1 §6 Self, in-person offers and invalid prices are excluded",
            Value(Lot("mE#87", 1), Lot("X", 2, instant: false), Lot("", 3), Lot("Y", 0), Lot("Z", 5, "gold")).Divine is null);
        check("P1 §6 A seller contributes only their cheapest offer",
            Value(Lot("S", 18), Lot("s", 9), Lot("S", 6)).Divine == 6);
        check("P1 §6 The owner's example has a median of five", Value(Lot("A", 1), Lot("B", 4), Lot("C", 5), Lot("D", 6), Lot("E", 8)).Text("div") == "5 div");
        check("P1 §7 No seller means no price and no frame", Value().Text("ex") == "?" && Value().Frame(settings) == CheckerFrame.None);
        foreach (int count in new[] { 1, 2, 3, 4 })
        {
            var quote = Value(Enumerable.Range(1, count).Select(i => Lot($"Seller{i}", 2 * i)).ToArray());
            check($"P1 §7 The median of {count} sellers carries the count and marker",
                quote.Sellers == count && quote.Text("div") == $"≈{count + 1} div" && quote.Frame(settings) != CheckerFrame.None);
        }
        var fraction = Value(Lot("P", 2.4m));
        check("P1 §3 A currency switch uses the same estimate with decimal comma",
            fraction.Text("div") == "≈2,4 div" && fraction.Text("ex") == "≈480 ex" && fraction.Text("chaos") == "≈19,2 chaos");
        check("P1 §3 A missing rate cannot give zero",
            new CheckerRates(200, 0).Estimate("Me", [Lot("Q", 2)]).Text("chaos") == "?");
        check("P1 §3 A small positive price never reads zero", Value(Lot("Q", 1, "ex")).Text("div") == "≈<0,1 div");
        foreach (var (amount, frame) in new[] { (29.99m, CheckerFrame.None), (30m, CheckerFrame.Green), (200m, CheckerFrame.Gold),
                     (1000m, CheckerFrame.Orange), (2000m, CheckerFrame.Red) })
            check($"P1 §5 A raw price of {amount} ex selects {frame}", Value(Lot("P", amount, "ex")).Frame(settings) == frame);
        check("P1 §5 A custom chaos threshold wins even when below the green limit",
            Value(Lot("C", 1, "chaos")).Frame(settings with { Red = new(1, "chaos") }) == CheckerFrame.Red);
        var broad = new[] { Lot("A", 10), Lot("B", 12), Lot("C", 14), Lot("D", 16), Lot("E", 18) };
        check("P1 §8 One exact seller prevents expansion", rates.Estimate("Me", [Lot("T", 7)], () => throw new Exception("Search widened")).Divine == 7);
        check("P1 §8 Expanded estimates stay approximate even at five sellers",
            rates.Estimate("Me", [Lot("Me", 5)], () => broad).Text("div") == "≈14 div");
        check("P1 §11 The view can explain a fallback even if it is also thin",
            rates.Estimate("Me", [], () => [Lot("Ally", 8)]).Expanded);
    }
}
