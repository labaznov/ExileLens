using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Ui.ViewModels;

// Editable input stays separate from the last saved price thresholds.
public sealed class CheckerSettingsViewModel(CheckerSettings settings) : ObservableObject
{
    public IReadOnlyList<CheckerLimitViewModel> Bands { get; } =
    [
        new("Green", "#46FA83", settings.Green),
        new("Gold", "#FFCA44", settings.Gold),
        new("Orange", "#FF8D32", settings.Orange),
        new("Red", "#FF4854", settings.Red),
    ];

    public int IntervalSeconds
    {
        get;
        set => SetProperty(ref field, CheckerSettings.Clamp(value));
    } = settings.IntervalSeconds;

    public string Tolerance
    {
        get;
        set
        {
            SetProperty(ref field, value);
            Invalid = false;
        }
    } = Shown(settings.Tolerance);

    public bool Invalid { get; private set => SetProperty(ref field, value); }

    internal static string Shown(decimal value) => value.ToString(CultureInfo.InvariantCulture).Replace(".", Texts.DecimalSeparator);

    public void Reworded()
    {
        if (Numbers.TryParse(Tolerance, out decimal value))
            Tolerance = Shown(value);
        foreach (var band in Bands)
            band.Reworded();
    }

    public CheckerSettings? Read()
    {
        Invalid = !Numbers.TryParse(Tolerance, out decimal value) || value is < 0 or > 100;
        var limits = Bands.Select(b => b.Read()).ToArray();
        if (Invalid || Bands.Any(b => b.Invalid))
            return null;
        return new CheckerSettings
        {
            Green = limits[0], Gold = limits[1], Orange = limits[2], Red = limits[3],
            Tolerance = value, IntervalSeconds = IntervalSeconds,
        };
    }
}

// One row in the frame colour legend.
public sealed class CheckerLimitViewModel(string name, string colour, CheckerLimit limit) : ObservableObject
{
    public string Colour { get; } = colour;
    public string Label => Texts.Get("Checker" + name);
    public string Unit { get; set; } = limit.Unit;
    public bool Invalid { get; private set => SetProperty(ref field, value); }
    public string Amount
    {
        get;
        set
        {
            SetProperty(ref field, value);
            Invalid = false;
        }
    } = CheckerSettingsViewModel.Shown(limit.Amount);

    public void Reworded()
    {
        OnPropertyChanged(nameof(Label));
        if (Numbers.TryParse(Amount, out decimal value))
            Amount = CheckerSettingsViewModel.Shown(value);
    }

    public CheckerLimit Read()
    {
        bool parsed = Numbers.TryParse(Amount, out decimal value);
        var result = new CheckerLimit(value, Unit);
        Invalid = !parsed || !result.Valid();
        return result;
    }
}
