using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Ui.ViewModels;
using Poe2Pricer.Ui.Views;

// The settings tab must work from an older profile without opening the real application.
internal static class CheckerSettingsTests
{
    public static void Run(Action<string, bool> check)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            string file = Path.Combine(folder.FullName, "settings.json");
            File.WriteAllText(file, """{"deferAboveExalted":41.9}""");
            var model = new MainViewModel(Settings.Load(file, out _), ["Standard"], RumourBook.LoadCached(folder.FullName), store: s => s.Save(file));
            var window = new MainWindow(model, "");
            WindowPicture.Of(window, 5);
            var interval = window.FindName("checkerInterval") as TextBox;
            check("P4 §4 An older profile starts at thirty seconds", interval?.Text == "30");
            if (interval != null)
            {
                foreach (var (input, expected) in new[] { ("0", "1"), ("999", "600"), ("abc", "600"), ("17", "17") })
                {
                    interval.SetCurrentValue(TextBox.TextProperty, input);
                    interval.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
                    check($"P4 §4 Interval input {input} resolves to {expected} seconds", interval.Text == expected);
                }
            }
            var rows = window.FindName("checkerBands") as ItemsControl;
            var tolerance = window.FindName("checkerTolerance") as TextBox;
            check("P1 §4 The checker has four editable frame thresholds", rows?.Items.Count == 4);
            check("P1 §10 An older profile starts at ten percent", tolerance?.Text == "10");
            check("P1 §4 Checker settings are localized", new[] { "TabChecker", "CheckerFrames", "CheckerTolerance", "InvalidChecker", "CheckerInterval", "CheckerIncrease", "CheckerDecrease" }
                .All(k => Texts.Has(k) && Texts.Languages.Select(l => Texts.In(l, k)).Distinct().Count() == 3));
            if (rows is null || tolerance is null)
                return;
            var amounts = Children<TextBox>(rows).ToArray();
            var units = Children<ComboBox>(rows).ToArray();
            check("P1 §4 The green, gold, orange and red limits start in the agreed units",
                amounts.Select(a => a.Text).SequenceEqual(["30", "1", "5", "10"])
                && units.Select(u => u.SelectedItem).SequenceEqual(["ex", "div", "div", "div"]));
            if (amounts.Length != 4 || units.Length != 4)
                return;
            for (int i = 0; i < 4; i++)
            {
                amounts[i].SetCurrentValue(TextBox.TextProperty, $"{i + 2},5");
                units[i].SetCurrentValue(ComboBox.SelectedItemProperty, "chaos");
            }
            tolerance.SetCurrentValue(TextBox.TextProperty, "17");
            check("P1 §4 The checker saves through the normal Save action", model.Settings.Save());
            string json = File.ReadAllText(file);
            var data = JsonNode.Parse(json)!;
            check("P1 §4 Checker thresholds leave Ritual unchanged", data["deferAboveExalted"]?.GetValue<decimal>() == 41.9m);
            var again = new MainWindow(new MainViewModel(Settings.Load(file, out _), ["Standard"], RumourBook.LoadCached(folder.FullName)), "");
            WindowPicture.Of(again, 5);
            check("P4 §4 A custom interval survives reopening", again.FindName("checkerInterval") is TextBox { Text: "17" });
            var restored = (ItemsControl)again.FindName("checkerBands");
            check("P1 §4 Four custom amounts and units survive reopening",
                Children<TextBox>(restored).Select(t => decimal.Parse(t.Text.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture))
                    .SequenceEqual([2.5m, 3.5m, 4.5m, 5.5m]) && Children<ComboBox>(restored).All(c => c.SelectedItem is "chaos"));
            check("P1 §10 The custom tolerance survives reopening", again.FindName("checkerTolerance") is TextBox { Text: "17" });
            tolerance.SetCurrentValue(TextBox.TextProperty, "101");
            check("P1 §10 Out of range tolerance cannot overwrite settings", !model.Settings.Save() && File.ReadAllText(file) == json);
            tolerance.SetCurrentValue(TextBox.TextProperty, "10");
            foreach (string input in new[] { "-0.1", "x", "" })
            {
                amounts[2].SetCurrentValue(TextBox.TextProperty, input);
                check($"P1 §4 Invalid amount '{input}' cannot overwrite settings", !model.Settings.Save() && File.ReadAllText(file) == json);
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private static IEnumerable<T> Children<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                yield return match;
            else
                foreach (var nested in Children<T>(child))
                    yield return nested;
        }
    }
}
