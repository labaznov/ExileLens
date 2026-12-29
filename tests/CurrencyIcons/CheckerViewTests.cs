using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Controls;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Ui.ViewModels;
using Poe2Pricer.Ui.Views;

// The visible workflow uses a synthetic tab. No request goes to the public site.
internal static class CheckerViewTests
{
    public static void Run(Action<string, bool> check)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var model = new MainViewModel(new Settings(), ["Standard"], RumourBook.LoadCached(folder.FullName), store: _ => { });
            var window = new MainWindow(model, "");
            var vm = model.Checker;
            string league = "Standard";
            vm.League = () => league;
            vm.Account = "Sample#87";
            JsonObject Item(int row, string name, int size) => new()
            {
                ["listing"] = new JsonObject
                {
                    ["account"] = new JsonObject { ["name"] = "Sample#87" },
                    ["stash"] = new JsonObject { ["name"] = "~price 71 divine", ["x"] = 0, ["y"] = row },
                },
                ["item"] = new JsonObject { ["typeLine"] = name, ["w"] = size, ["h"] = size },
            };
            var entries = new List<JsonObject> { Item(0, "Ring", 1), Item(8, "Shield", 2), Item(10, "Chaos Orb", 1) };
            vm.Discover = (l, account, _) => Task.FromResult(new CheckerTabs(account, l,
                new Dictionary<string, List<JsonObject>> { ["~price 71 divine"] = entries }, false));
            vm.Exclusions = () => ["Chaos Orb"];
            int searches = 0;
            vm.Evaluate = (l, owner, item, tolerance, token) =>
            {
                searches++;
                var rates = new CheckerRates(200, 8);
                return Task.FromResult(rates.Estimate(owner, [new CheckerOffer("Other", item["w"]!.GetValue<int>() == 1 ? 2.4m : 10, "div", true)]));
            };
            vm.LoadCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            check("P1 §12 Discovery shows tab counts without starting a price search", vm.Tabs.Single().Count == 3 && searches == 0);
            vm.Selected = vm.Tabs.Single();
            check("P1 §1 The user must choose a tab size", !vm.CheckCommand.CanExecute(null));
            vm.Size = 12;
            vm.CheckCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            var picture = WindowPicture.Of(window, 5);
            if (Environment.GetEnvironmentVariable("EXILE_CHECKER_PREVIEW") is { Length: > 0 } path)
                WindowPicture.Save(picture, path);
            check("P1 §2 The grid binds to two non-exchange items", window.FindName("checkerItems") is ItemsControl { Items.Count: 2 } && searches == 2);
            check("P1 §9 A shield covers the two cells at its real position", vm.Tiles[1].Top == 8 * vm.Cell && vm.Tiles[1].Width == 2 * vm.Cell);
            vm.Unit = "div";
            check("P1 §7 A thin price has a frame and a count", vm.Tiles[0].Price == "≈2,4" && vm.Tiles[0].Count == "1" && vm.Tiles[0].Frame == CheckerFrame.Gold);
            vm.Unit = "chaos";
            check("P1 §3 Currency changes do not repeat the search or recolour the frame",
                searches == 2 && vm.Tiles[0].Price == "≈19,2" && vm.Tiles[0].Frame == CheckerFrame.Gold);
            var good = vm.Evaluate;
            vm.Evaluate = (l, owner, item, tolerance, token) => item["w"]!.GetValue<int>() == 1
                ? throw new System.Net.Http.HttpRequestException("Fixture", null, System.Net.HttpStatusCode.BadRequest)
                : good(l, owner, item, tolerance, token);
            vm.CheckCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            check("P1 §13 A rejected filter leaves the next item priced", vm.Tiles[0].Price == "?" && vm.Tiles[1].Frame == CheckerFrame.Red);
            vm.Evaluate = (l, owner, item, tolerance, token) =>
            {
                vm.StopCommand.Execute(null);
                token.ThrowIfCancellationRequested();
                return good(l, owner, item, tolerance, token);
            };
            vm.CheckCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            check("P1 §13 Cancellation leaves no permanent pending markers", vm.Tiles.All(t => t.Price != "…") && vm.Idle);
            vm.Size = 24;
            var zoom = window.FindName("checkerZoom") as CheckBox;
            zoom?.SetCurrentValue(CheckBox.IsCheckedProperty, true);
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            var scroll = window.FindName("checkerScroll") as ScrollViewer;
            check("P1 §9 The quad grid can be enlarged to read individual prices",
                scroll?.HorizontalScrollBarVisibility == ScrollBarVisibility.Auto && scroll.VerticalScrollBarVisibility == ScrollBarVisibility.Auto);
            int beforeLeagueChange = searches;
            vm.Evaluate = good;
            league = "Another";
            vm.CheckCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            check("P1 §12 A different league invalidates the discovery", searches == beforeLeagueChange && vm.Tiles.Count == 0 && vm.Tabs.Count == 0);
            vm.LoadCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            vm.Selected = vm.Tabs.Single();
            vm.Account = "Someone";
            check("P1 §12 A different account invalidates the tab list", vm.Tabs.Count == 0);
            vm.Account = "Sample#87";
            vm.LoadCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            vm.Selected = vm.Tabs.Single();
            league = "Changed";
            vm.Refresh();
            check("P1 §12 An applied league change immediately clears the selection", vm.Selected is null && vm.Tabs.Count == 0);
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
