using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using Poe2Pricer.App;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Ui.ViewModels;
using Poe2Pricer.Ui.Views;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// Checks the browser boundary without touching a player profile.
internal static class BrowserTradeTests
{
    public static void Warning(Action<string, bool> check)
    {
        using var folder = new TradeBoundaryTests.Folder();
        var model = new MainViewModel(new Settings(), ["Standard"], RumourBook.LoadCached(folder.Path));
        var vm = model.Checker;
        int calls = 0;
        vm.Connect = () => Task.FromResult(++calls == 2);
        vm.Disconnect = () => Task.CompletedTask;
        vm.Account = "Sample";
        vm.Connected = true;
        int checks = 0;
        vm.Verify = _ => { checks++; throw new TradeNotAskedException("Sign in", NotAsked.Login); };
        var window = new MainWindow(model, "");
        var alert = window.FindName("tradeAlert") as Border;
        var tabs = (TabControl)window.FindName("tabs");
        tabs.SelectedIndex = 5;
        check("P11 §2 Selecting Price check validates a saved session once", checks == 1 && !vm.Connected && calls == 0);
        var image = WindowPicture.Of(window, 5, 720);
        if (Environment.GetEnvironmentVariable("EXILE_ALERT_PREVIEW") is { Length: > 0 } path)
            WindowPicture.Save(image, path);
        check("P11 §1 A visible red warning after expiry", alert is { Visibility: Visibility.Visible,
            ActualHeight: > 20, BorderBrush: SolidColorBrush brush } && brush.Color.R > brush.Color.G * 1.5);
        check("P11 §1 Localised warning", Texts.Has("BrowserWarning") &&
            Texts.Languages.Select(l => Texts.In(l, "BrowserWarning")).Distinct().Count() == 3);
        check("P11 §1 Signed out blocks tab search", !vm.LoadCommand.CanExecute(null));
        check("P11 §5 Sign-in caption can grow with the language", window.FindName("tradeReconnect") is Button sign &&
            double.IsNaN(sign.Width) && sign.ActualWidth > 0 && window.FindName("tradeLogin") is Button login && double.IsNaN(login.Width));
        check("P11 §5 Do not repeat the same message in Price check", window.FindName("tradeSaved") is TextBlock { Visibility: Visibility.Collapsed });
        tabs.SelectedIndex = 0;
        var button = window.FindName("tradeReconnect") as Button;
        check("P11 §1 Global recovery button", alert?.Visibility == Visibility.Visible && button?.Command == vm.LoginCommand);
        vm.LoginCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
        check("P11 §1 Cancel keeps the warning", calls == 1 && alert?.Visibility == Visibility.Visible);
        vm.LoginCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
        check("P11 §1 Explicit sign-in hides warning without repeating discovery", calls == 2 && vm.Connected &&
            alert?.Visibility == Visibility.Collapsed && vm.LoadCommand.CanExecute(null) && vm.Tabs.Count == 0);
        check("P11 §1 Connected hides the warning", alert is { Visibility: Visibility.Collapsed });
        check("P11 §2 Signed out selection never opens the browser", checks == 1);
    }

    public static async Task Run(Action<string, bool> check)
    {
        foreach (var key in new[] { "BrowserLogin", "BrowserRequired", "BrowserExit", "BrowserUnavailable", "BrowserReady" })
            check("P10 §1 Three languages for " + key, Texts.Has(key) &&
                Texts.Languages.Select(l => Texts.In(l, key)).Distinct().Count() == 3);
        using var folder = new TradeBoundaryTests.Folder();
        var model = new MainViewModel(new Settings(), ["Standard"], RumourBook.LoadCached(folder.Path));
        int sign = 0, reset = 0;
        model.Checker.Connect = () => { sign++; return Task.FromResult(true); };
        model.Checker.Disconnect = () => { reset++; return Task.CompletedTask; };
        await model.Checker.LoginCommand.ExecuteAsync(null);
        check("P10 §1 Explicit sign-in, no implicit search", sign == 1 && model.Checker.Connected && model.Checker.Tabs.Count == 0);
        await model.Checker.DisconnectCommand.ExecuteAsync(null);
        check("P10 §1 Disconnect", reset == 1 && !model.Checker.Connected);
        check("P10 §5 Can clear a browser after a cancelled login", model.Checker.DisconnectCommand.CanExecute(null));
        var checker = model.Checker;
        checker.Connected = true;
        checker.Verify = _ => throw new TimeoutException();
        await checker.InspectAsync();
        check("P11 §2 Browser timeout keeps saved login and reports the error", checker.Connected &&
            checker.Status == Texts.Get("BrowserUnavailable"));
        var inspection = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        checker.Verify = _ => inspection.Task;
        var pending = checker.InspectAsync();
        await checker.LoginCommand.ExecuteAsync(null);
        inspection.SetException(new TradeNotAskedException("stale", NotAsked.Login));
        await pending;
        check("P11 §2 Stale verification cannot disconnect a fresh sign-in", checker.Connected && sign == 2);
        checker.League = () => "Standard";
        checker.Account = "Sample";
        checker.Evaluate = (_, _, _, _, _) => throw new InvalidOperationException();
        checker.Discover = async (_, _, token) => { await Task.Delay(TimeSpan.FromSeconds(4), token); throw new TimeoutException(); };
        var lookup = checker.LoadCommand.ExecuteAsync(null);
        checker.Expire();
        await lookup.WaitAsync(TimeSpan.FromSeconds(1));
        check("P11 §2 Expiry interrupts pending lookup and unlocks login", !checker.Connected &&
            checker.LoginCommand.CanExecute(null) && checker.Status == Texts.Get("BrowserRequired"));
        using var browser = new BrowserTrade(folder.Path);
        using var empty = new TradeClient(() => null, handler: browser) { Journal = folder.Journal };
        try { await empty.TabsAsync("Standard", "Test", default); check("P10 §1 No profile blocks", false); }
        catch (TradeNotAskedException e) { check("P10 §1 No profile, no network or start", e.Reason == NotAsked.Login &&
            !File.Exists(Path.Combine(folder.Path, "trade-requests.log"))); }
        foreach (var url in new[] { "http://www.pathofexile.com/api/trade2/data/static", "https://www.pathofexile.com.invalid/api/trade2/data/static",
            TradeClient.Host + "/login", "https://user@www.pathofexile.com/api/trade2/data/static", TradeClient.Host + "/api/trade2/search/poe2/Standard" })
            check("P10 §2 Reject other destinations or verb " + new Uri(url).Host, !BrowserTrade.Allows(HttpMethod.Get, new(url)));
        check("P10 §2 Do not allow the interactive browser to start Trade", !BrowserTrade.Interactive(new(TradeClient.Host + "/api/trade2/data/static")) &&
            !BrowserTrade.Interactive(new(TradeClient.Host + "/trade2/search/poe2/Standard")) && BrowserTrade.Interactive(new(TradeClient.Host + "/login")));
        check("P10 §2 No redirection to another login site", !BrowserTrade.Interactive(new("https://www.pathofexile.com.example.org/login")));
        check("P10 §2 Search fetch static", BrowserTrade.Allows(HttpMethod.Post, new(TradeClient.Host + "/api/trade2/search/poe2/A%20B")) &&
            BrowserTrade.Allows(HttpMethod.Get, new(TradeClient.Host + "/api/trade2/fetch/a,b?query=key&realm=poe2")) &&
            BrowserTrade.Allows(HttpMethod.Get, new(TradeClient.Host + "/api/trade2/data/static")));
        foreach (int status in new[] { 401, 403 })
        {
            using var refused = new Site(status);
            using var trade = new TradeClient(() => null, handler: refused) { Journal = folder.Journal };
            try { await trade.TabsAsync("Standard", "Sample", default); check("P10 §3 session denial", false); }
            catch (TradeNotAskedException e) { check($"P10 §3 {status} expires session without fallback", e.Reason == NotAsked.Login && refused.Expired && refused.Sent == 1); }
        }
        foreach (var (status, payload, location, lost) in new (int, string, string?, bool)[] {
            (400, """{"error":{"code":8}}""", null, true), (200, """{"error":{"code":8}}""", null, true),
            (302, "", "/login?return=home", true), (302, "", "/other", false),
            (400, """{"error":{"code":2}}""", null, false), (429, """{"error":{"code":3}}""", null, false),
            (200, "{", null, false), (500, "down", null, false), (0, "", null, false) })
        {
            using var service = new Site(status, payload: payload, location: location);
            using var query = new TradeClient(() => null, handler: service) { Journal = folder.Journal };
            bool login = false;
            try { await query.TabsAsync("Standard", "Sample", default); }
            catch (TradeNotAskedException e) { login = e.Reason == NotAsked.Login; }
            catch (CheckerDiscoveryException) { }
            check($"P11 §3 HTTP {status} {location} expires={lost}", service.Sent == 1 && service.Expired == lost && login == lost);
        }
        using var site = new Site(200);
        using var client = new TradeClient(() => null, handler: site) { Journal = folder.Journal };
        await client.TabsAsync("Standard", "Sample", default);
        try { await client.TabsAsync("Standard", "Sample", default); check("P10 §3 account cap", false); }
        catch (TradeNotAskedException) { check("P10 §3 Account cap even with permissive IP rule", site.Sent == 1); }
        using var warm = new Site(200, true);
        using var shared = new TradeClient(() => null, handler: warm) { Journal = folder.Journal };
        await shared.TabsAsync("Standard", "Sample", default);
        try { await shared.TabsAsync("Standard", "Sample", default); check("P10 §5 account state", false); }
        catch (TradeNotAskedException) { check("P10 §5 Prior account activity observed in headers", warm.Sent == 1); }
    }

    private sealed class Site(int status, bool warm = false, string? payload = null, string? location = null) : HttpMessageHandler, ITradeSession
    {
        public int Sent;
        public bool Expired;
        public Task Ready(CancellationToken token) => Task.CompletedTask;
        public void Expire() => Expired = true;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Sent++;
            if (status == 0) throw new HttpRequestException("Offline");
            var response = new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(payload ?? """{"result":[],"total":0}""", Encoding.UTF8, "application/json") };
            if (location != null) response.Headers.Location = new Uri(location, UriKind.Relative);
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Ip", "100:1:0");
            response.Headers.TryAddWithoutValidation("X-Rate-Limit-Account", warm ? "40:120:30" : "1:120:0");
            if (warm)
                response.Headers.TryAddWithoutValidation("X-Rate-Limit-Account-State", "40:120:30");
            return Task.FromResult(response);
        }
    }
}
