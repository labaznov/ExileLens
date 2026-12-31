using Microsoft.Web.WebView2.Core;
using System.IO;
using System.Net.Http;
using System.Windows.Threading;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.App;

// One user-controlled browser profile for all Trade commands, with no alternate transport.
internal sealed class BrowserTrade(string folder) : HttpMessageHandler, ITradeSession
{
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly string profile = Path.Combine(folder, "trade-browser");
    private readonly string marker = Path.Combine(folder, "trade-browser", "enabled");
    private Task<CoreWebView2Environment>? environment;
    private BrowserChannel? channel;
    private readonly SemaphoreSlim gate = new(1, 1);
    private volatile bool expired;
    internal Action? Expired { get; set; }
    internal bool Connected => !expired && File.Exists(marker);

    internal static bool Allows(HttpMethod method, Uri uri)
    {
        if (!uri.IsAbsoluteUri || uri.Scheme != "https" || uri.Host != "www.pathofexile.com" ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
            return false;
        string path = uri.AbsolutePath;
        return method == HttpMethod.Post && path.StartsWith("/api/trade2/search/poe2/", StringComparison.Ordinal)
            || method == HttpMethod.Get && (path.StartsWith("/api/trade2/fetch/", StringComparison.Ordinal) || path == "/api/trade2/data/static");
    }

    internal static bool Trade(Uri uri)
    {
        string path = Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/');
        return path.StartsWith("trade", StringComparison.OrdinalIgnoreCase) || path.StartsWith("api/trade", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool Interactive(Uri uri) => uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        !Trade(uri) && uri.Host is "www.pathofexile.com" or "pathofexile.com" or "www.pathofexile2.com" or "pathofexile2.com"
            or "steamcommunity.com" or "login.steampowered.com" or "store.steampowered.com" or "www.epicgames.com"
            or "accounts.epicgames.com" or "login.live.com" or "account.live.com" or "id.sonyentertainmentnetwork.com";

    private async Task<CoreWebView2Environment> EnvironmentAsync()
    {
        if (environment is null || environment.IsFaulted)
            environment = CoreWebView2Environment.CreateAsync(null, profile);
        return await environment.WaitAsync(Tuning.Control.RequestTimeout);
    }

    private async Task<BrowserChannel> Channel() => channel ??= await BrowserChannel.Open(await EnvironmentAsync());

    internal async Task<bool> Login()
    {
        if (!await gate.WaitAsync(Tuning.Control.RequestTimeout))
            throw new TimeoutException();
        try
        {
            Invalidate();
            var dialog = new BrowserLogin(await EnvironmentAsync());
            if (!await dialog.ShowAsync())
                return false;
            await File.WriteAllTextAsync(marker, "WebView2");
            expired = false;
            return true;
        }
        finally { gate.Release(); }
    }

    internal async Task Disconnect()
    {
        if (!await gate.WaitAsync(Tuning.Control.RequestTimeout))
            throw new TimeoutException();
        try
        {
            Invalidate();
            await (await Channel()).Clear().WaitAsync(Tuning.Control.RequestTimeout);
        }
        finally { gate.Release(); }
    }

    private void Invalidate()
    {
        expired = true;
        if (File.Exists(marker))
            File.Delete(marker);
    }

    public void Expire()
    {
        expired = true;
        try { Invalidate(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        dispatcher.BeginInvoke(() => { if (!Connected) Expired?.Invoke(); });
    }

    public Task Ready(CancellationToken token)
    {
        if (!Connected)
        {
            if (!expired)
                Expire();
            throw new TradeNotAskedException(Texts.Get("BrowserRequired"), NotAsked.Login);
        }
        return Invoke(async () =>
        {
            if (!Connected || !await (await Channel()).Signed().WaitAsync(token))
            {
                Expire();
                throw new TradeNotAskedException(Texts.Get("BrowserRequired"), NotAsked.Login);
            }
            return true;
        }, token);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
        Invoke(async () =>
        {
            if (!Connected || channel is null)
                throw new TradeNotAskedException(Texts.Get("BrowserRequired"), NotAsked.Login);
            if (request.RequestUri is not { } address || !Allows(request.Method, address) ||
                !request.Options.TryGetValue(TradeClient.Permission, out var allowed))
                throw new TradeNotAskedException(Texts.Get("TradeDisabled"));
            var body = request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(token);
            token.ThrowIfCancellationRequested();
            if (!allowed())
                throw new TradeNotAskedException(Texts.Get("TradeDisabled"));
            try { return await channel.Request(address, body, token); }
            catch
            {
                channel.Dispose();
                channel = null;
                throw;
            }
        }, token);

    private Task<T> Invoke<T>(Func<Task<T>> work, CancellationToken token) =>
        dispatcher.InvokeAsync(async () =>
        {
            if (!await gate.WaitAsync(TimeSpan.Zero, token))
                throw new TradeNotAskedException(Texts.Get("BrowserUnavailable"), NotAsked.Browser);
            try { return await work(); }
            catch (TradeNotAskedException) { throw; }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                throw new TradeNotAskedException(Texts.Get("BrowserUnavailable"), NotAsked.Browser);
            }
            finally { gate.Release(); }
        }, DispatcherPriority.Normal, token).Task.Unwrap().WaitAsync(token);

    protected override void Dispose(bool disposing)
    {
        if (disposing && channel is not null)
        {
            if (dispatcher.CheckAccess()) channel.Dispose();
            else dispatcher.BeginInvoke(channel.Dispose);
        }
        base.Dispose(disposing);
    }
}
