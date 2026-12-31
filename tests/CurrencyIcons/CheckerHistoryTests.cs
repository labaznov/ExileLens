using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Controls;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Ui.ViewModels;
using Poe2Pricer.Ui.Views;

// The list is local to the test profile and uses only fictional public names.
internal static class CheckerHistoryTests
{
    public static void Run(Action<string, bool> check)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            string file = Path.Combine(folder.FullName, "checker-accounts.json");
            MainViewModel Model() => new(new Settings(), ["Test"], RumourBook.LoadCached(folder.FullName), store: _ => { });
            var vm = Model().Checker;
            vm.History(file);
            check("P6 §1 A new profile starts empty", vm.Account.Length == 0 && vm.Recent.Count == 0);
            vm.Account = "Sample#87";
            check("P6 §1 Typing alone writes nothing", !File.Exists(file));
            void Find(CheckerViewModel view) => view.LoadCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(4)).GetAwaiter().GetResult();
            foreach (string name in new[] { "A#1", "B#2", "C#3", "D#4", "E#5", "F#6", " c#3 " })
            {
                vm.Account = name;
                Find(vm);
            }
            check("P6 §2 Only the latest five distinct names survive offline", vm.Recent.SequenceEqual(["c#3", "F#6", "E#5", "D#4", "B#2"]));
            var model = Model();
            var restored = model.Checker;
            restored.History(file);
            check("P6 §2 Startup restores the last search without discovery", restored.Account == "c#3" && restored.Recent.SequenceEqual(vm.Recent) && restored.Tabs.Count == 0);
            var window = new MainWindow(model, "");
            var picture = WindowPicture.Of(window, 5);
            if (Environment.GetEnvironmentVariable("EXILE_ANGE_FRAMES") is string path)
                WindowPicture.Save(picture, Path.Combine(path, "accounts.png"));
            var picker = window.FindName("checkerAccount") as ComboBox;
            check("P6 §1 Search is editable and shows history", picker is { IsEditable: true, Items.Count: 5, Text: "c#3" });
            restored.League = () => "Test";
            restored.Discover = (league, account, _) => Task.FromResult(new CheckerTabs(account, league,
                new Dictionary<string, List<JsonObject>> { ["Shop"] = [] }, false));
            restored.Evaluate = (_, _, _, _, _) => throw new InvalidOperationException();
            Find(restored);
            check("P6 §1 Discovery preserves the account and finds tabs", restored.Account == "c#3" && restored.Tabs.Count == 1);
            if (picker != null)
                picker.SelectedIndex = 2;
            check("P6 §2 Selecting another name clears results", restored.Tabs.Count == 0 && restored.Account == "E#5");
            Find(restored);
            check("P6 §2 Reordering a selected name keeps it and its tabs", restored.Account == "E#5" && restored.Recent.First() == "E#5" && restored.Tabs.Count == 1);
            restored.ForgetCommand.Execute(null);
            var clean = Model().Checker;
            clean.History(file);
            check("P6 §3 Forget clears memory and disk", restored.Account == "" && restored.Recent.Count == 0 && clean.Account == "" && clean.Recent.Count == 0);
            File.WriteAllText(file, "{");
            clean.History(file);
            check("P6 §3 Invalid history cannot prevent startup", clean.Recent.Count == 0);
            restored.History(folder.FullName);
            restored.Account = "X#9";
            Find(restored);
            check("P6 §3 Unwritable storage does not prevent lookup", restored.Tabs.Count == 1 && restored.Recent.First() == "X#9");
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
