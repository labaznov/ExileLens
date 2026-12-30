namespace Poe2Pricer.Core.Market;

// One inclusive border threshold in the unit chosen for this colour.
public sealed record CheckerLimit(decimal Amount, string Unit)
{
    public bool Valid() => Amount >= 0 && Unit is "ex" or "chaos" or "div";
}

// Only the trade tab uses these limits. Ritual has its own defer threshold.
public sealed record CheckerSettings
{
    public CheckerLimit Green { get; init; } = new(30, "ex");
    public CheckerLimit Gold { get; init; } = new(1, "div");
    public CheckerLimit Orange { get; init; } = new(5, "div");
    public CheckerLimit Red { get; init; } = new(10, "div");
    public decimal Tolerance { get; init; } = 10;

    public int IntervalSeconds { get; init => field = Clamp(value); } = 30;

    public static int Clamp(int seconds) => Math.Clamp(seconds, 1, 600);

    public bool Valid() => Tolerance is >= 0 and <= 100 && Green?.Valid() == true && Gold?.Valid() == true
        && Orange?.Valid() == true && Red?.Valid() == true;
}
