using System.Globalization;

namespace Poe2Pricer.Core.Market;

public enum CheckerSource { Ange, Cache, Ninja }

public enum CheckerFrame { None, Green, Gold, Orange, Red }

// One comparable listing in the seller’s currency, before filtering by account.
public sealed record CheckerOffer(string Seller, decimal Amount, string Unit, bool Instant);

// The rates are frozen for a check so that a change of display currency cannot move borders.
public sealed record CheckerRates(decimal ExaltedPerDivine, decimal ChaosPerDivine)
{
    internal decimal Rate(string unit) => unit switch
    {
        "div" => 1,
        "ex" => ExaltedPerDivine,
        "chaos" => ChaosPerDivine,
        _ => 0,
    };

    public CheckerQuote Estimate(string owner, IEnumerable<CheckerOffer> exact, Func<IEnumerable<CheckerOffer>>? wider = null)
    {
        var prices = Cheapest(owner, exact);
        bool expanded = prices.Length == 0 && wider is not null;
        if (expanded)
            prices = Cheapest(owner, wider!());
        int count = prices.Length;
        if (count == 0)
            return new(this, null, 0, false);
        decimal low = prices[(count - 1) / 2], high = prices[count / 2];
        return new(this, low + (high - low) / 2, count, expanded);
    }

    private decimal[] Cheapest(string owner, IEnumerable<CheckerOffer> offers) =>
        offers.Where(o => o.Instant && o.Amount > 0 && Rate(o.Unit) > 0 && !string.IsNullOrWhiteSpace(o.Seller)
                && !o.Seller.Trim().Equals(owner.Trim(), StringComparison.OrdinalIgnoreCase))
            .GroupBy(o => o.Seller.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Min(o => o.Amount / Rate(o.Unit)))
            .Order().Take(5).ToArray();
}

// A missing quote is different from a cheap item. Only display text is rounded.
public sealed record CheckerQuote(CheckerRates Rates, decimal? Divine, int Sellers, bool Expanded)
{
    public CheckerSource Source { get; init; }

    public string Text(string unit)
    {
        if (Divine is not { } value || Rates.Rate(unit) <= 0)
            return "?";
        decimal amount = decimal.Round(value * Rates.Rate(unit), 1, MidpointRounding.AwayFromZero);
        string number = amount == 0 ? "<0,1" : amount.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',');
        return (Expanded || Sellers < 5 ? "≈" : "") + number + " " + unit;
    }

    public CheckerFrame Frame(CheckerSettings settings)
    {
        bool Meets(CheckerLimit limit) => Rates.Rate(limit.Unit) > 0 && Divine >= limit.Amount / Rates.Rate(limit.Unit);
        if (Meets(settings.Red))
            return CheckerFrame.Red;
        if (Meets(settings.Orange))
            return CheckerFrame.Orange;
        if (Meets(settings.Gold))
            return CheckerFrame.Gold;
        return Meets(settings.Green) ? CheckerFrame.Green : CheckerFrame.None;
    }
}
