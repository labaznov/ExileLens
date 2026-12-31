using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.App;

// Authentication stays in the visible site. The overlay gets only the user's decision.
internal sealed class BrowserLogin : Window
{
    private readonly WebView2 page = new();
    private readonly TextBlock domain = new() { Foreground = Brushes.Turquoise, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock hint = new() { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Text = Texts.Get("BrowserHelp") };
    private readonly Button use = new() { Content = Texts.Get("BrowserActivate"), Padding = new Thickness(18, 8, 18, 8), IsEnabled = false };
    private readonly TaskCompletionSource<bool> decision = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal BrowserLogin(CoreWebView2Environment environment)
    {
        Title = "Exile Lens · " + Texts.Get("BrowserLogin");
        Width = 1000;
        Height = 800;
        MaxWidth = SystemParameters.WorkArea.Width;
        MaxHeight = SystemParameters.WorkArea.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(9, 20, 30));
        var layout = new DockPanel();
        var header = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(use, Dock.Right);
        header.Children.Add(use);
        var text = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        text.Children.Add(domain);
        text.Children.Add(hint);
        header.Children.Add(text);
        layout.Children.Add(header);
        layout.Children.Add(page);
        Content = layout;
        Loaded += async (_, _) =>
        {
            try
            {
                await page.EnsureCoreWebView2Async(environment).WaitAsync(Tuning.Control.RequestTimeout);
                if (decision.Task.IsCompleted) return;
                var web = page.CoreWebView2;
                web.Settings.AreHostObjectsAllowed = false;
                web.Settings.IsWebMessageEnabled = false;
                web.Settings.IsPasswordAutosaveEnabled = false;
                web.Settings.IsGeneralAutofillEnabled = false;
                web.Settings.AreDevToolsEnabled = false;
                web.NewWindowRequested += (_, e) => e.Handled = true;
                web.DownloadStarting += (_, e) => e.Cancel = true;
                web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
                web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
                web.WebResourceRequested += (_, e) =>
                {
                    if (Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri) && BrowserTrade.Trade(uri))
                        e.Response = environment.CreateWebResourceResponse(null, 403, "Blocked", "");
                };
                web.NavigationStarting += (_, e) =>
                {
                    use.IsEnabled = false;
                    if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) || !BrowserTrade.Interactive(uri))
                    {
                        e.Cancel = true;
                        return;
                    }
                    domain.Text = uri.GetLeftPart(UriPartial.Authority);
                };
                web.NavigationCompleted += (_, e) =>
                {
                    var address = new Uri(web.Source);
                    use.IsEnabled = e.IsSuccess && address.GetLeftPart(UriPartial.Authority) == TradeClient.Host &&
                        !address.AbsolutePath.TrimEnd('/').EndsWith("/login", StringComparison.OrdinalIgnoreCase);
                    if (!e.IsSuccess) hint.Text = Texts.Get("BrowserUnavailable");
                };
                web.Navigate(TradeClient.Host + "/login");
            }
            catch (Exception error) { Fail(error); }
        };
        use.Click += async (_, _) =>
        {
            try
            {
                if (!await BrowserChannel.Signed(page.CoreWebView2).WaitAsync(Tuning.Control.RequestTimeout))
                {
                    hint.Text = Texts.Get("BrowserMissing");
                    return;
                }
                if (decision.TrySetResult(true)) Close();
            }
            catch (Exception error) { Fail(error); }
        };
        Closed += (_, _) =>
        {
            decision.TrySetResult(false);
            page.Dispose();
        };
    }

    private void Fail(Exception error)
    {
        if (decision.TrySetException(error)) Close();
    }

    internal Task<bool> ShowAsync()
    {
        Show();
        return decision.Task;
    }
}
