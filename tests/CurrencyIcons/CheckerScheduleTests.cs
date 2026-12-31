using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls.Primitives;
using TextBox = System.Windows.Controls.TextBox;
using Poe2Pricer.App;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Ui.ViewModels;
using Poe2Pricer.Ui.Views;

// Drive the same checker commands as the window without spending a server request or real minute.
internal static class CheckerScheduleTests
{
    public static async Task Run(Action<string, bool> check)
    {
        using var root = new Folder();
        using var icons = new IconStore(root.Path, fetch: false);
        if (Environment.GetEnvironmentVariable("EXILE_CHECKER_TIMER") is { Length: > 0 } path)
            await Preview(icons, root.Path, path);
        await Layout(check, icons, root.Path, false);
        await Layout(check, icons, root.Path, true);
        await Adjust(check, icons, root.Path);
        await Pace(check, icons);
        await Limits(check, icons);
        await Discovery(check, icons);
        await Budget(check, icons);
        await Journal(check, icons, root.Path);
        await Changes(check, icons);
        check("P3 §3 Every window language explains the check and both waits", Texts.Languages.All(l =>
            Texts.In(l, "CheckerHint").Contains("GGG") && Texts.In(l, "CheckerInterval").Length > 0 && Texts.In(l, "CheckerNext", "00:17").Contains("00:17")
            && Texts.In(l, "CheckerResume", "29:55").Contains("29:55")));
    }

    private static async Task Preview(IconStore icons, string folder, string path)
    {
        string language = Texts.Language;
        try
        {
            Texts.Language = "ru";
            var model = new MainViewModel(new Settings(), ["League"], RumourBook.LoadCached(folder), store: _ => { });
            var window = new MainWindow(model, "");
            using var tab = new Tab(icons, model.Checker);
            await tab.Select(14);
            tab.Site.Refusals[4] = 1795;
            tab.When("29:55", () => WindowPicture.Save(WindowPicture.Of(window, 5), path));
            await tab.View.CheckCommand.ExecuteAsync(null);
        }
        finally
        {
            Texts.Language = language;
        }
    }

    private static async Task Layout(Action<string, bool> check, IconStore icons, string folder, bool partial)
    {
        var model = new MainViewModel(new Settings(), ["League"], RumourBook.LoadCached(folder), store: _ => { });
        using var tab = new Tab(icons, model.Checker, partial ? "Hardcore Conquerors of Wraeclast" : "Conquerors of Wraeclast");
        await tab.Select(2, partial: partial);
        tab.Site.Refusals[4] = 87;

        (double Row, double Arrow) Position(string state)
        {
            var window = new MainWindow(model, "");
            var picture = WindowPicture.Of(window, 5, partial ? 550 : double.PositiveInfinity);
            if (!partial && Environment.GetEnvironmentVariable("EXILE_CHECKER_LAYOUT") is { Length: > 0 } path)
                WindowPicture.Save(picture, Path.Combine(path, state + ".png"));
            var panel = (UIElement)window.FindName("tabs");
            double Top(string name) => ((UIElement)window.FindName(name)).TranslatePoint(new System.Windows.Point(), panel).Y;
            return (Top("checkerZoom"), Top("checkerIncrease"));
        }

        (double Row, double Arrow) pause = default, limit = default;
        tab.When("00:30", () => pause = Position("pause"));
        tab.When("01:27", () => limit = Position("limit"));
        await tab.View.CheckCommand.ExecuteAsync(null);
        var done = Position("done");
        check($"P5 §1 Stop row and arrows stay put (partial={partial}, pause={pause}, limit={limit}, done={done})",
            pause.Row > 0 && pause.Arrow > pause.Row && pause == done && limit == done);
    }

    private static async Task Adjust(Action<string, bool> check, IconStore icons, string folder)
    {
        var model = new MainViewModel(new Settings(), ["League"], RumourBook.LoadCached(folder), store: _ => { });
        var window = new MainWindow(model, "");
        WindowPicture.Of(window, 5);
        var up = window.FindName("checkerIncrease") as RepeatButton;
        var down = window.FindName("checkerDecrease") as RepeatButton;
        var field = window.FindName("checkerInterval") as TextBox;
        check("P4 §2 Both arrows and the seconds field are present", up != null && down != null && field != null);
        if (up == null || down == null || field == null)
            return;

        using var tab = new Tab(icons, model.Checker);
        await tab.Select(3);
        bool enabled = false;
        tab.When("00:25", () =>
        {
            enabled = up.IsEnabled && down.IsEnabled && field.IsEnabled && !tab.View.Idle;
            up.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            tab.When("00:31", () => down.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)));
        });
        await tab.View.CheckCommand.ExecuteAsync(null);
        check("P4 §2 Live arrows extend the current pause then shorten the next one",
            enabled && tab.Site.Starts.SequenceEqual([0, 31, 61]) && tab.Messages.Count(m => m.Contains("00:26")) == 3);

        await tab.Select(6);
        tab.When("00:20", () =>
        {
            field.SetCurrentValue(TextBox.TextProperty, "5");
            field.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
        });
        await tab.View.CheckCommand.ExecuteAsync(null);
        check("P4 §2 A shorter pause already elapsed continues immediately and sets the next gap",
            tab.Site.Starts.TakeLast(3).SequenceEqual([61, 71, 76]));

        await tab.Select(8);
        tab.Site.Refusals[tab.Site.Events.Count + 1] = 87;
        tab.When("01:26", () => down.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)));
        await tab.View.CheckCommand.ExecuteAsync(null);
        check("P4 §3 The server deadline stays fixed and the next pause uses the new value",
            tab.Site.Starts.TakeLast(3).SequenceEqual([76, 163, 167]));
    }

    private static async Task Pace(Action<string, bool> check, IconStore icons)
    {
        using var tab = new Tab(icons);
        await tab.Select(14, duplicate: true);
        await tab.View.CheckCommand.ExecuteAsync(null);
        check("P4 §1 Fourteen comparisons have thirteen default pauses",
            tab.Site.Starts.SequenceEqual(Enumerable.Range(0, 14).Select(i => i * 30)) && tab.Clock.Seconds == 390);
        check("P3 §1 Equivalent cells share a price and a slot", tab.View.Tiles.Count == 15 &&
            tab.View.Tiles.All(t => t.Quote?.Divine == 7) && tab.Site.Starts.Count == 14);
        check("P3 §3 The next item counts down alongside progress", tab.Messages.Any(m => m.Contains("2 / 15") && m.Contains("00:30"))
            && tab.Messages.Any(m => m.Contains("00:29")) && tab.View.Status.EndsWith("15 / 15"));
        int before = tab.Clock.Seconds;
        await tab.View.CheckCommand.ExecuteAsync(null);
        check("P3 §1 A warm tab spends no time or requests", tab.Site.Starts.Count == 14 && tab.Clock.Seconds == before
            && tab.View.Tiles.All(t => t.Quote?.Source == CheckerSource.Cache));
        await tab.Select(17);
        await tab.View.CheckCommand.ExecuteAsync(null);
        check("P3 §1 Three missing estimates wait only twice", tab.Site.Starts.TakeLast(3).SequenceEqual([390, 420, 450]));
        using var full = new Tab(icons);
        await full.Select(31);
        await full.View.CheckCommand.ExecuteAsync(null);
        check("P4 §1 A larger tab also waits thirty seconds between comparisons", full.Site.Starts.SequenceEqual(Enumerable.Range(0, 31).Select(i => i * 30)));
        using var quad = new Tab(icons);
        await quad.Select(121);
        await quad.View.CheckCommand.ExecuteAsync(null);
        check("P3 §1 A crowded tab cannot compress comparisons into a burst", quad.Site.Starts.Count == 121 && quad.Clock.Seconds == 3600);
    }

    private static async Task Limits(Action<string, bool> check, IconStore icons)
    {
        using var tab = new Tab(icons);
        await tab.Select(3);
        tab.Site.Refusals[4] = 1795;
        tab.Site.Refusals[5] = -71;
        bool held = false;
        tab.View.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(tab.View.Timer) && tab.View.Timer.Contains("29:54"))
                held = !tab.View.Idle && !tab.View.CheckCommand.CanExecute(null) && tab.View.StopCommand.CanExecute(null)
                    && tab.View.Tiles[0].Quote?.Divine == 7 && tab.View.Status.Contains("1 / 3");
        };
        await tab.View.CheckCommand.ExecuteAsync(null);
        check("P3 §2 Repeated 429 responses retry just the interrupted fetch after delta and date",
            tab.Site.Events.SequenceEqual(["P0", "G0", "P30", "G30", "G1825", "G1896", "P1926", "G1926"]));
        check("P3 §3 A long wait counts down while completed prices and Stop stay available", held &&
            tab.Messages.Any(m => m.Contains("29:55")) && tab.Messages.Any(m => m.Contains("01:11")));
        check("P3 §3 Completion clears the timer and fills the remaining cells",
            tab.View.Status.EndsWith("3 / 3") && tab.View.Timer == "" && tab.View.Idle && tab.View.Tiles.All(t => t.Quote?.Divine == 7));
        using var local = new Tab(icons);
        local.Site.Rule = "2:93:60";
        await local.Select(2);
        await local.View.CheckCommand.ExecuteAsync(null);
        check("P3 §2 The client waits out a long local limit before sending", local.Site.Starts.SequenceEqual([0, 93])
            && local.Messages.Any(m => m.Contains("01:03")) && local.View.Tiles[1].Quote?.Divine == 7);
        using var failed = new Tab(icons);
        failed.Site.Error = true;
        await failed.Select(1);
        await failed.View.CheckCommand.ExecuteAsync(null);
        check("P3 §2 Unrelated failures do not retry", failed.Site.Events.SequenceEqual(["P0"]) && failed.View.Status == Texts.Get("CheckerFailed"));
    }

    private static async Task Discovery(Action<string, bool> check, IconStore icons)
    {
        using var tab = new Tab(icons);
        tab.Site.Refusals[1] = 0;
        bool free = false;
        tab.When("00:59", () => free = tab.Available());
        await tab.View.LoadCommand.ExecuteAsync(null);
        check("P3 §2 The waiting checker releases the shared request gate", free);
        check("P3 §2 A refused discovery waits a minute without a Retry-After header and resends its body",
            tab.Site.Events.SequenceEqual(["P0", "P60", "G60"]) && tab.View.Tabs.SingleOrDefault()?.Count == 1);
        using var stopped = new Tab(icons);
        stopped.Site.Refusals[1] = 1795;
        stopped.When("29:54", () => stopped.View.StopCommand.Execute(null));
        await stopped.View.LoadCommand.ExecuteAsync(null);
        check("P3 §4 Stop cancels a server countdown before any retry", stopped.Site.Events.SequenceEqual(["P0"])
            && stopped.Clock.Seconds == 1 && stopped.View.Idle && stopped.View.Status == Texts.Get("CheckerStopped"));
        await stopped.View.LoadCommand.ExecuteAsync(null);
        check("P3 §2 Stopping cannot reset the shared deadline", stopped.Site.Events.SequenceEqual(["P0", "P1795", "G1795"]));
    }

    private static async Task Budget(Action<string, bool> check, IconStore icons)
    {
        using var fallback = new Tab(icons);
        fallback.Site.Refusals[1] = int.MinValue;
        fallback.Site.Refusals[2] = int.MaxValue;
        await fallback.View.LoadCommand.ExecuteAsync(null);
        check("P8 §3 The first fallback input is an explicit zero", fallback.Site.Zero);
        check("P8 §3 Zero and past deadlines cannot spin", fallback.Site.Events.SequenceEqual(["P0", "P60", "P120", "G120"]));
        using var search = new Tab(icons);
        search.Site.Refusals[1] = 5;
        search.Site.Refusals[2] = -9;
        search.Site.Refusals[3] = 64;
        await search.View.LoadCommand.ExecuteAsync(null);
        check("P8 §3 A third rejection ends discovery without another countdown",
            search.Site.Events.SequenceEqual(["P0", "P5", "P14"]) && search.Clock.Seconds == 14 &&
            search.View.Idle && search.View.Timer == "" && search.View.Status.Contains("429") && search.View.Tabs.Count == 0);
        await search.View.LoadCommand.ExecuteAsync(null);
        check("P8 §3 A new action respects the last refusal before starting",
            search.Site.Events.SequenceEqual(["P0", "P5", "P14", "P78", "G78"]) && search.View.Tabs.Count == 1);

        using var pages = new Tab(icons);
        pages.Site.Pages = 2;
        pages.Site.Refusals[1] = 1;
        pages.Site.Refusals[3] = 2;
        pages.Site.Refusals[5] = 3;
        await pages.View.LoadCommand.ExecuteAsync(null);
        check("P8 §3 One discovery shares its two retries across search and all fetch pages",
            pages.Site.Events.SequenceEqual(["P0", "P1", "G1", "G3", "G3"]) && pages.View.Status.Contains("429"));

        using var items = new Tab(icons);
        await items.Select(4);
        items.Site.Refusals[1] = 2;
        items.Site.Refusals[5] = 3;
        items.Site.Refusals[7] = 4;
        await items.View.CheckCommand.ExecuteAsync(null);
        check("P8 §3 Distinct items cannot reset the retry budget and completed quotes survive",
            items.Site.Events.SequenceEqual(["P0", "P2", "G2", "P32", "G32", "G35", "P65"]) &&
            items.View.Tiles.Count(t => t.Quote?.Divine == 7) == 2 && items.View.Status.Contains("429") && items.View.Idle);
        check("P8 §3 The stop message explains the 429 in every language",
            Texts.Languages.All(l => Texts.In(l, "CheckerExhausted", 30).Contains("429")));
    }

    private static async Task Journal(Action<string, bool> check, IconStore icons, string folder)
    {
        using var tab = new Tab(icons, journal: folder);
        tab.Site.Refusals[1] = 3;
        await tab.View.LoadCommand.ExecuteAsync(null);
        tab.View.Selected = tab.View.Tabs.Single();
        tab.View.Size = 12;
        await tab.View.CheckCommand.ExecuteAsync(null);
        await tab.View.CheckCommand.ExecuteAsync(null);
        string file = Path.Combine(folder, "trade-requests.log");
        string[] lines = File.Exists(file) ? File.ReadAllLines(file) : [];
        var sends = lines.Where(s => s.Contains("event=start")).ToArray();
        check("P8 §1 A refusal and a cache hit yield exactly one start per actual send",
            sends.Length == 5 && sends.Length == tab.Site.Events.Count && lines.Length == 10 &&
            sends[0].Contains("source=FindTabs step=Search attempt=1") && sends[1].Contains("source=FindTabs step=Search attempt=2")
            && sends[2].Contains("source=FindTabs step=Fetch attempt=1") && sends[3].Contains("source=Exact step=Search attempt=1")
            && sends[4].Contains("source=Exact step=Fetch attempt=1") && lines.Count(s => s.Contains("status=429")) == 1);
        check("P8 §1 No account name, tab content or URLs in the request log", lines.Length > 0 &&
            lines.All(s => !s.Contains(tab.View.Account) && !s.Contains("Seller#") && !s.Contains("/api/") && !s.Contains("Ring")));
    }

    private static async Task Changes(Action<string, bool> check, IconStore icons)
    {
        using var tab = new Tab(icons);
        await tab.Select(2);
        tab.When("00:29", () => tab.View.StopCommand.Execute(null));
        await tab.View.CheckCommand.ExecuteAsync(null);
        check("P3 §4 Stop during spacing keeps completed prices and cancels pending cells", tab.Site.Starts.SequenceEqual([0])
            && tab.View.Tiles[0].Quote?.Divine == 7 && tab.View.Tiles[1].Price == "?" && tab.View.Status == Texts.Get("CheckerStopped"));
        using var other = new Tab(icons);
        other.Site.Refusals[1] = 47;
        other.When("00:46", () =>
        {
            other.View.League = () => "Other";
            other.View.Refresh();
        });
        await other.View.LoadCommand.ExecuteAsync(null);
        check("P3 §4 A league change during discovery prevents a stale retry",
            other.Site.Events.SequenceEqual(["P0"]) && other.Clock.Seconds == 1 && other.View.Idle && other.View.Tabs.Count == 0);
    }

    // One account, a selectable grid and a synthetic instant-buyout site.
    private sealed class Tab : IDisposable
    {
        public Clock Clock { get; } = new();
        public Market Site { get; }
        public List<string> Messages { get; } = [];
        public CheckerViewModel View { get; }
        private readonly TradeClient trade;
        private readonly Folder logs = new();

        public Tab(IconStore icons, CheckerViewModel? view = null, string league = "League", string? journal = null)
        {
            View = view ?? new CheckerViewModel(new CheckerSettingsViewModel(new CheckerSettings()));
            View.Account = "Owner#724";
            var book = new PriceBook(league);
            book.UseCurrencyRate(JsonNode.Parse("""{"core":{"primary":"divine","rates":{"exalted":173,"chaos":9}}}""")!);
            Site = new Market(Clock);
            trade = new TradeClient(() => book, handler: Site, clock: Clock)
            {
                Journal = new TradeJournal(journal ?? logs.Path, Clock),
            };
            CheckerBinding.Connect(View, trade, () => book, icons, [], schedule: Clock);
            View.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(View.Status) or nameof(View.Timer))
                    Messages.Add(View.Status + Environment.NewLine + View.Timer);
            };
        }

        public void When(string text, Action action)
        {
            void Trigger(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (e.PropertyName != nameof(View.Timer) || !View.Timer.Contains(text))
                    return;
                View.PropertyChanged -= Trigger;
                action();
            }
            View.PropertyChanged += Trigger;
        }

        public async Task Select(int count, bool duplicate = false, bool partial = false)
        {
            var listings = Enumerable.Range(0, count + (duplicate ? 1 : 0)).Select(i => Listing(i, i == count ? 0 : i)).ToList();
            View.Discover = (league, owner, _) => Task.FromResult(new CheckerTabs(owner, league,
                new Dictionary<string, List<JsonObject>> { ["Tab"] = listings }, partial));
            await View.LoadCommand.ExecuteAsync(null);
            View.Selected = View.Tabs.Single();
            View.Size = 24;
        }

        private static JsonObject Listing(int index, int type) => new()
        {
            ["listing"] = new JsonObject
            {
                ["account"] = new JsonObject { ["name"] = "Owner#724" },
                ["stash"] = new JsonObject { ["name"] = "Tab", ["x"] = index % 24, ["y"] = index / 24 },
            },
            ["item"] = new JsonObject { ["baseType"] = $"Base{type}", ["rarity"] = "Normal", ["w"] = 1, ["h"] = 1 },
        };

        public bool Available()
        {
            // A second caller must see the active limit immediately, without joining the wait.
            using var source = new CancellationTokenSource();
            var probe = trade.TabsAsync("League", View.Account, source.Token);
            source.Cancel();
            return probe.IsFaulted && probe.Exception?.InnerException is TradeNotAskedException;
        }

        public void Dispose()
        {
            trade.Dispose();
            logs.Dispose();
        }
    }

    // Refusals are keyed by request ordinal. A negative duration encodes an HTTP date.
    private sealed class Market(Clock clock) : HttpMessageHandler
    {
        public List<string> Events { get; } = [];
        public List<int> Starts { get; } = [];
        public Dictionary<int, int> Refusals { get; } = [];
        public string Rule { get; set; } = "100:10:60";
        public int Pages { get; set; } = 1;
        public bool Zero { get; private set; }
        public bool Error { get; set; }
        private string? type;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            bool post = request.Method == HttpMethod.Post;
            Events.Add((post ? "P" : "G") + clock.Seconds);
            if (post)
            {
                Starts.Add(clock.Seconds);
                type = (await request.Content!.ReadFromJsonAsync<JsonObject>(token))!["query"]!["type"]?.ToString();
            }
            var reply = new HttpResponseMessage();
            reply.Headers.Add("X-Rate-Limit-Ip", Rule);
            if (Refusals.TryGetValue(Events.Count, out int seconds))
            {
                reply.StatusCode = HttpStatusCode.TooManyRequests;
                if (seconds == int.MinValue)
                    reply.Headers.RetryAfter = new(TimeSpan.Zero);
                else if (seconds == int.MaxValue)
                    reply.Headers.RetryAfter = new(clock.GetUtcNow().AddSeconds(-38));
                else if (seconds > 0)
                    reply.Headers.RetryAfter = new(TimeSpan.FromSeconds(seconds));
                else if (seconds < 0)
                    reply.Headers.RetryAfter = new(clock.GetUtcNow().AddSeconds(-seconds));
                if (Events.Count == 1)
                    Zero = reply.Headers.RetryAfter?.Delta == TimeSpan.Zero;
            }
            else if (Error)
                reply.StatusCode = HttpStatusCode.ServiceUnavailable;
            else if (post && Pages > 1)
                reply.Content = JsonContent.Create(new { id = "k", total = 11, result = Enumerable.Range(0, 11).Select(i => "lot" + i) });
            else if (post)
                reply.Content = JsonContent.Create(new { id = "k", total = 1, result = new[] { "lot" } });
            else
                reply.Content = JsonContent.Create(new { result = new[] { new
                {
                    listing = new { account = new { name = type == null ? "Owner#724" : "Seller#541" },
                        stash = new { name = "Tab", x = 0, y = 0 }, price = new { amount = 7, currency = "divine" } },
                    item = new { baseType = type ?? "Ring", rarity = "Normal", w = 1, h = 1 },
                } } });
            return reply;
        }
    }

    // One-shot delay timers advance virtual time immediately, including the countdown ticks.
    private sealed class Clock : TimeProvider, ITimer
    {
        public int Seconds { get; private set; }
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddSeconds(Seconds);
        public override long GetTimestamp() => Seconds * TimestampFrequency;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Seconds += (int)Math.Ceiling(dueTime.TotalSeconds);
            if (Seconds > 5000)
                throw new TimeoutException("Runaway checker timer");
            callback(state);
            return this;
        }
        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    // Only the icon store needs a temporary directory.
    private sealed class Folder : IDisposable
    {
        private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory();
        public string Path => folder.FullName;
        public void Dispose() => folder.Delete(true);
    }
}
