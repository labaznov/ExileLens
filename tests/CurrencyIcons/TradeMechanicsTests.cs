using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Core.Tablets;
using Poe2Pricer.Core.Waystones;
using Poe2Pricer.App;
using Poe2Pricer.Ui.ViewModels;
using Poe2Pricer.Ui.Views;
using System.Windows.Controls;
using Open = Poe2Pricer.Core.TooltipGameWindow.Open;

// A decoded frame enters the same label and exact-key path as a real tooltip.
internal static class TradeMechanicsTests
{
    public static void Controls(Action<string, bool> check)
    {
        var folder = Directory.CreateTempSubdirectory("p8-controls-");
        try { Controls(check, folder.FullName); }
        finally { folder.Delete(true); }
    }

    private static void Controls(Action<string, bool> check, string folder)
    {
        string file = Path.Combine(folder, "settings.json");
        var keys = new[] { "tradeWaystones", "tradeTablets", "tradeGems" };
        foreach (var (name, index) in new[] { (keys[0], 3), (keys[1], 4), (keys[2], 1) })
        {
            var model = new MainViewModel(new Settings(), ["Standard"], RumourBook.LoadCached(folder), store: s => s.Save(file));
            var window = new MainWindow(model, "");
            var tabs = (TabControl)window.FindName("tabs");
            WindowPicture.Of(window, index);
            var box = window.FindName(name) as CheckBox;
            check($"P8 §7 {name} has a separate unchecked box on tab {index}", box is { IsChecked: false, ActualWidth: > 0 } &&
                tabs.SelectedIndex == index && box.Content?.ToString() == Texts.Get("MechanicTrade"));
            box?.SetCurrentValue(CheckBox.IsCheckedProperty, true);
            var saved = model.Settings.Save() ? JsonNode.Parse(File.ReadAllText(file)) : null;
            check($"P8 §7 Saving {name} cannot enable another mechanic",
                saved?[name]?.GetValue<bool>() == true && keys.Where(k => k != name).All(k => saved?[k]?.GetValue<bool>() != true));
            box?.SetCurrentValue(CheckBox.IsCheckedProperty, false);
        }
        check("P8 §7 The expedition tab is named explicitly", Texts.In("ru", "TabRumours") == "Экспедиция");
        check("P8 §7 Trade permission and disabled-key hints have translations", new[] { "MechanicTrade", "TipMechanicTrade", "TipGemTrade", "TradeDisabled" }
            .All(key => Texts.Has(key) && Texts.Languages.Select(l => Texts.In(l, key)).Distinct().Count() == 3));
    }

    public static async Task Run(Action<string, bool> check)
    {
        var folder = Directory.CreateTempSubdirectory("p8-mechanics-");
        try
        {
            using var frame = new GameCapture.Frame(new Mat(1, 1, MatType.CV_8UC3), new Box(0, 0, 1, 1));
            using var pipeline = new Pipeline("data/catalog", "data/ui", new IconStore(folder.FullName, fetch: false));
            var book = new PriceBook("Fixture");
            var prices = Task.FromResult(book);
            var rumours = RumourBook.LoadCached(folder.FullName);
            await Revocation(check, book, folder.FullName);
            await Dispatch(check, book, folder.FullName);
            await Follow(check, frame, pipeline, book, rumours);
            foreach (bool tablet in new[] { false, true })
            {
                string key = tablet ? "tradeTablets" : "tradeWaystones";
                string other = tablet ? "tradeWaystones" : "tradeTablets";
                foreach (var (allow, live, hotkey, observe, expected) in new[]
                {
                    (key, true, false, false, 0), ("legacy", true, false, false, 0),
                    ("legacy", true, true, false, 0), (other, true, true, false, 0),
                    (key, false, true, false, 0), (key, true, true, true, 0), (key, true, true, false, 1),
                })
                {
                    var json = new JsonObject { ["liveTradePrice"] = live, [allow] = true };
                    var settings = json.Deserialize<Settings>(JsonFiles.Options)!;
                    var context = new LookContext(rumours, settings, _ => { }, Observe: observe);
                    var site = new Search();
                    using var trade = new TradeClient(() => book, handler: site)
                        { OverlaySettings = settings, Journal = new TradeJournal(folder.FullName, TimeProvider.System) };
                    var kind = new TooltipGameWindow(pipeline, trade);
                    var stone = new WaystoneReading("Fixture", 13, 3, 10, null, null, null, null, [], false, []);
                    var tile = new TabletReading("Synthetic", TabletMods.Kinds.First(), 11, 72, [], []);
                    var reading = new TooltipGameWindow.Reading(tablet ? null : stone, tablet ? tile : null);
                    var shown = new Open(kind, new Box(3, 5, 460, 254), reading, 1, null, Hosted: tablet);
                    var open = hotkey ? TooltipGameWindow.Exact(shown)! : shown;
                    for (int i = 0; i < 4; i++)
                    {
                        var next = (Open)(await open.LabelAsync(frame, prices, context)).Next;
                        if (next.Fetch is { } fetch)
                            await fetch.Task.WaitAsync(TimeSpan.FromSeconds(2));
                        open = next;
                    }
                    if (expected == 1)
                    {
                        var unset = await shown.LabelAsync(frame, prices, context with { Settings = settings with { ExactKey = "" } });
                        check($"P8 §7 An unset {key} binding has a clear hint", Texts.Has("TradeUnbound") && unset.Status.Contains(Texts.Get("TradeUnbound")));
                        var different = tablet ? new TooltipGameWindow.Reading(null, tile with { Uses = 4 }) :
                            new TooltipGameWindow.Reading(stone with { Tier = 15 }, null);
                        var changed = shown with { Reading = different };
                        check($"P8 §6 A delayed {key} cannot jump to changed values", TooltipGameWindow.Exact(changed, shown) is null);
                        check($"P8 §6 A delayed {key} can still request the original reading", TooltipGameWindow.Exact(shown, shown) is Open { Exact: true });
                        var line = File.ReadAllLines(Path.Combine(folder.FullName, "trade-requests.log")).Last();
                        check($"P8 §1 {key} identifies the manual key in the journal", line.Contains(tablet ? "source=TabletKey" : "source=WaystoneKey"));
                        check($"P8 §6 The {key} key is consumed by the first label", open is Open { Exact: false });
                    }
                    check($"P8 §§6–7 {key} permit={allow} master={live} key={hotkey} observe={observe} sends={expected} actual={site.Sent}",
                        site.Sent == expected);
                }
            }
        }
        finally { folder.Delete(true); }
    }

    // The stash forwards the key to its nested tooltip and puts the result back in the host.
    private sealed record Host(IOpenWindow Tooltip) : IOpenWindow, ITooltipHost
    {
        public IGameWindow Window => Tooltip.Window;
        public IOpenWindow WithTooltip(IOpenWindow tooltip) => new Host(tooltip);
        public Glance Glance(Mat frame, PriceBook? ready, LookContext context) => Tooltip.Glance(frame, ready, context);
        public Task<IOpenWindow?> FollowAsync(GameCapture.Frame frame, LookContext context) => Tooltip.FollowAsync(frame, context);
        public Task<Picture> LabelAsync(GameCapture.Frame frame, Task<PriceBook> prices, LookContext context) => Tooltip.LabelAsync(frame, prices, context);
    }

    private static async Task Follow(Action<string, bool> check, GameCapture.Frame frame, Pipeline pipeline, PriceBook book, RumourBook rumours)
    {
        var settings = new Settings { TradeTablets = true, TradeWaystones = true };
        var context = new LookContext(rumours, settings, _ => { });
        foreach (bool hosted in new[] { false, true })
        foreach (bool tablet in new[] { false, true })
        foreach (int? value in new int?[] { 4, 10, null })
        {
            var site = new Search();
            using var logs = new TradeBoundaryTests.Folder();
            using var client = new TradeClient(() => book, handler: site) { OverlaySettings = settings, Journal = logs.Journal };
            var kind = new TooltipGameWindow(pipeline, client);
            TooltipGameWindow.Reading Read(int? number) => tablet
                ? new(null, new TabletReading("North", TabletMods.Kinds.First(), number, 72, [], []))
                : new(new WaystoneReading("North", 13, 3, number, null, null, null, null, [], false, []), null);
            var first = new Open(kind, new Box(3, 5, 460, 254), Read(10), 1, null, Hosted: hosted);
            IOpenWindow Wrap(Open shown) => hosted ? new Host(shown) : shown;
            var pressed = TooltipGameWindow.Exact(Wrap(first))!;
            var next = Wrap(first with { Reading = first.Reading.Merge(Read(value)) });
            var open = TooltipGameWindow.Exact(next, pressed) ?? next;
            var picture = await open.LabelAsync(frame, Task.FromResult(book), context);
            if (picture.Next is Open { Fetch: { } fetch })
                await fetch.Task.WaitAsync(TimeSpan.FromSeconds(2));
            check($"P8 §6 Follow preserves a delayed key only for compatible readings hosted={hosted} tablet={tablet} 10->{value?.ToString() ?? "missing"} sent={site.Sent}",
                site.Sent == (value == 4 ? 0 : 1));
        }
    }

    private static async Task Dispatch(Action<string, bool> check, PriceBook book, string folder)
    {
        var saved = new Settings { TradeWaystones = true };
        var site = new Search();
        var path = Path.Combine(folder, "dispatch");
        var clock = new Before();
        using var trade = new TradeClient(() => book, handler: site) { Journal = new TradeJournal(path, clock), OverlaySettings = saved };
        clock.Revoke = () => trade.OverlaySettings = new Settings();
        var item = new WaystoneReading("Fixture", 13, 3, 10, null, null, null, null, [], false, []);
        await trade.ForKeyAsync(item, 10, book.League, CancellationToken.None);
        check("P8 §7 Revocation while preparing an attempt suppresses both HTTP and its journal entry",
            site.Sent == 0 && !File.Exists(Path.Combine(path, "trade-requests.log")));
        var quota = new Search();
        using var limited = new TradeClient(() => book, handler: quota) { OverlaySettings = new Settings(), Journal = trade.Journal };
        await limited.ForKeyAsync(item, 10, book.League, CancellationToken.None);
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(800));
        try
        {
            foreach (int tier in new[] { 12, 14 })
                await limited.ForProfileAsync(new WaystoneProfile { TierMin = tier }, book.League, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        check("P8 §7 A locally denied lookup leaves both initial search permits available", quota.Sent == 2);
    }

    // Saving disabled settings at the timestamp boundary deterministically models a slow journal.
    private sealed class Before : TimeProvider
    {
        public Action? Revoke { get; set; }
        public override DateTimeOffset GetUtcNow()
        {
            Revoke?.Invoke();
            return DateTimeOffset.UnixEpoch;
        }
    }

    private static async Task Revocation(Action<string, bool> check, PriceBook book, string folder)
    {
        var saved = JsonSerializer.Deserialize<Settings>("""{"liveTradePrice":true,"tradeGems":true}""", JsonFiles.Options)!;
        var site = new Search();
        using var trade = new TradeClient(() => book, handler: site) { OverlaySettings = saved, Journal = new TradeJournal(folder, TimeProvider.System) };
        site.Revoke = () => trade.OverlaySettings = new Settings();
        using var prices = new GemPrices(trade, Path.Combine(folder, "queue.json"), spacing: TimeSpan.Zero);
        prices.Read(book, [new(1, "Skill: Voltaic Barrier", 100), new(1, "Support: Runic Infusion", 170)], null, true);
        await prices.Completion.WaitAsync(TimeSpan.FromSeconds(3));
        check("P8 §7 Revocation after gem search forbids its fetch and the already queued second gem", site.Sent == 1);
    }

    // No remote transport, one optional listing for the revocation test.
    private sealed class Search : HttpMessageHandler
    {
        public int Sent { get; private set; }
        public Action? Revoke { get; set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Sent++;
            if (Sent == 1 && Revoke is not null)
            {
                Revoke();
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = JsonContent.Create(new { id = "k", total = 1, result = new[] { "lot" } }) });
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = JsonContent.Create(new { total = 0, result = Array.Empty<string>() }) });
        }
    }
}
