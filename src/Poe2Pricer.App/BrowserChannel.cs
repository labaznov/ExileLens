using Microsoft.Web.WebView2.Core;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows.Interop;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.App;

// A non-interactive WebView in the sign-in profile. Only one pre-approved document is allowed.
internal sealed class BrowserChannel : IDisposable
{
    private readonly HwndSource parent;
    private readonly CoreWebView2Controller controller;
    private readonly CoreWebView2 web;
    private Uri? target;
    private string method = "";
    private bool sent;
    private TaskCompletionSource<HttpResponseMessage>? pending;

    private BrowserChannel(HwndSource parent, CoreWebView2Controller controller)
    {
        this.parent = parent;
        this.controller = controller;
        controller.IsVisible = false;
        web = controller.CoreWebView2;
        web.Settings.IsScriptEnabled = false;
        web.Settings.IsWebMessageEnabled = false;
        web.Settings.AreHostObjectsAllowed = false;
        web.Settings.AreDevToolsEnabled = false;
        web.Settings.AreDefaultScriptDialogsEnabled = false;
        web.Settings.IsBuiltInErrorPageEnabled = false;
        web.Settings.IsPasswordAutosaveEnabled = false;
        web.Settings.IsGeneralAutofillEnabled = false;
        web.NewWindowRequested += (_, e) => e.Handled = true;
        web.DownloadStarting += (_, e) => e.Cancel = true;
        web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        web.NavigationStarting += (_, e) =>
        {
            if (e.IsRedirected || target is null || !target.Equals(new Uri(e.Uri)))
            {
                e.Cancel = true;
                if (e.IsRedirected && TradeClient.LoginPage(e.Uri))
                    pending?.TrySetResult(LoginRedirect(HttpStatusCode.Redirect));
                else if (e.IsRedirected)
                    pending?.TrySetException(new HttpRequestException("Trade redirect blocked"));
            }
        };
        web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        web.WebResourceRequested += (_, e) =>
        {
            if (!sent && target is not null && e.ResourceContext == CoreWebView2WebResourceContext.Document &&
                method == e.Request.Method && target.Equals(new Uri(e.Request.Uri)))
                sent = true;
            else
                e.Response = web.Environment.CreateWebResourceResponse(null, 403, "Blocked", "");
        };
        web.WebResourceResponseReceived += Receive;
        web.ProcessFailed += (_, _) => pending?.TrySetException(new HttpRequestException("Trade browser stopped"));
    }

    internal static async Task<BrowserChannel> Open(CoreWebView2Environment environment)
    {
        var parent = new HwndSource(new HwndSourceParameters("Exile Lens Trade") { WindowStyle = unchecked((int)0x80000000), Width = 8, Height = 8 });
        try
        {
            var controller = await environment.CreateCoreWebView2ControllerAsync(parent.Handle);
            return new BrowserChannel(parent, controller);
        }
        catch
        {
            parent.Dispose();
            throw;
        }
    }

    internal Task<bool> Signed() => Signed(web);

    // Check membership only. WebView2 owns session data, its contents never enter HttpClient.
    internal static async Task<bool> Signed(CoreWebView2 browser) =>
        (await browser.CookieManager.GetCookiesAsync(Core.Market.TradeClient.Host + "/api/trade2/")).Any(c => c.Name == "POESESSID");

    internal async Task Clear() => await web.Profile.ClearBrowsingDataAsync();

    internal async Task<HttpResponseMessage> Request(Uri uri, byte[]? body, CancellationToken token)
    {
        if (pending is not null)
            throw new InvalidOperationException("Trade browser busy");
        token.ThrowIfCancellationRequested();
        using var data = body is null ? null : new MemoryStream(body, writable: false);
        method = data is null ? "GET" : "POST";
        string headers = "Accept: application/json\r\nCache-Control: no-cache\r\n" +
            (data is null ? "" : "Content-Type: application/json; charset=utf-8\r\n");
        var request = web.Environment.CreateWebResourceRequest(uri.AbsoluteUri, method, data, headers);
        target = uri;
        sent = false;
        pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            web.NavigateWithWebResourceRequest(request);
            return await pending.Task.WaitAsync(token);
        }
        finally
        {
            pending = null;
            target = null;
            if (token.IsCancellationRequested)
                web.Stop();
        }
    }

    private static HttpResponseMessage LoginRedirect(HttpStatusCode status) =>
        new(status) { Headers = { Location = new Uri("/login", UriKind.Relative) } };

    private async void Receive(object? sender, CoreWebView2WebResourceResponseReceivedEventArgs e)
    {
        var current = pending;
        if (current is null)
            return;
        try
        {
            if (target is null || !target.Equals(new Uri(e.Request.Uri)) || method != e.Request.Method)
                return;
            var view = e.Response;
            int status = view.StatusCode;
            var response = status is >= 300 and < 400 && view.Headers.Contains("Location") &&
                TradeClient.LoginPage(view.Headers.GetHeader("Location"))
                ? LoginRedirect((HttpStatusCode)status) : new HttpResponseMessage((HttpStatusCode)status);
            foreach (var header in new[] { "Retry-After", "X-Rate-Limit-Policy", "X-Rate-Limit-Rules", "X-Rate-Limit-Ip",
                "X-Rate-Limit-Ip-State", "X-Rate-Limit-Account", "X-Rate-Limit-Account-State", "X-Rate-Limit-Client", "X-Rate-Limit-Client-State" })
                if (view.Headers.Contains(header))
                    response.Headers.TryAddWithoutValidation(header, view.Headers.GetHeader(header));
            // Never retain an HTML sign-in or challenge page in the diagnostic log.
            if (view.Headers.Contains("Content-Type") && view.Headers.GetHeader("Content-Type").Contains("text/html", StringComparison.OrdinalIgnoreCase))
            {
                if (response.IsSuccessStatusCode)
                    response.StatusCode = HttpStatusCode.Unauthorized;
            }
            else if (status is < 300 or >= 400)
            {
                using var timer = new CancellationTokenSource(status == 429 ? TimeSpan.FromMilliseconds(150) : Tuning.Control.RequestTimeout);
                try
                {
                    using var stream = await view.GetContentAsync().WaitAsync(timer.Token);
                    if (stream is not null)
                    {
                        byte[] bytes = await Task.Run(() => Read(stream, response.IsSuccessStatusCode), timer.Token).WaitAsync(timer.Token);
                        response.Content = new ByteArrayContent(bytes);
                    }
                }
                catch (Exception) when (!response.IsSuccessStatusCode)
                {
                    // Preserve the actual HTTP status and Retry-After even if the body is unavailable.
                }
            }
            if (current != pending || !current.TrySetResult(response))
                response.Dispose();
        }
        catch (Exception)
        {
            current.TrySetException(new HttpRequestException("Trade browser could not read the response"));
        }
    }

    private static byte[] Read(Stream stream, bool success)
    {
        long limit = success ? Tuning.Control.ResponseLimit : 4096;
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[16384];
        while (buffer.Length <= limit)
        {
            int read = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, limit + 1 - buffer.Length));
            if (read == 0) return buffer.ToArray();
            buffer.Write(chunk, 0, read);
        }
        if (!success) return buffer.ToArray();
        throw new InvalidDataException("Trade browser response too large");
    }

    public void Dispose()
    {
        pending?.TrySetCanceled();
        web.WebResourceResponseReceived -= Receive;
        controller.Close();
        parent.Dispose();
    }
}
