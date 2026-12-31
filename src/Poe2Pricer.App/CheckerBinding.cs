using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Ui.ViewModels;

namespace Poe2Pricer.App;

// The checker uses the overlay's single trade queue, league and validated art cache.
public static class CheckerBinding
{
    public static void Connect(CheckerViewModel checker, TradeClient trade, Func<PriceBook?> prices, IconStore icons, IEnumerable<string> exchange,
        string? file = null, TimeProvider? schedule = null)
    {
        checker.League = () => prices()?.League;
        checker.Exclusions = () => exchange.Concat(prices()?.Images.Keys ?? []);
        checker.Schedule = schedule;
        Func<TimeSpan, CancellationToken, Task>? wait = schedule is null ? null : checker.LimitAsync;
        checker.Discover = (league, owner, token) => trade.TabsAsync(league, owner, token, wait, checker.Retries);
        var clock = schedule ?? TimeProvider.System;
        var cache = new CheckerCache(file, clock);
        checker.Preview = (league, owner, item, tolerance) =>
            prices() is { } book && book.League == league
                ? cache.Find(book, owner, item, tolerance) ?? book.Reference(item, clock.GetUtcNow())
                : null;
        checker.Evaluate = async (league, owner, item, tolerance, token) =>
        {
            token.ThrowIfCancellationRequested();
            if (prices() is not { } book || book.League != league)
                throw new TradeNotAskedException(new TradeAnswer(null, NotAsked.NoRates).Reason());
            // Another slot in this same pass may have just completed the very same query.
            if (cache.Find(book, owner, item, tolerance) is { } hit)
                return hit;
            var quote = await trade.QuoteAsync(book, owner, item, tolerance, token, wait, checker.Retries).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            cache.Save(league, owner, item, tolerance, quote);
            return quote;
        };
        checker.Art = async (url, token) =>
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
                || uri.Host != "web.poecdn.com" || !uri.IsDefaultPort || uri.UserInfo.Length != 0)
                return null;
            string key = "checker_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)));
            await icons.EnsureAsync([(key, url)], token);
            if (icons.Get(key) is not { } pixels)
                return null;
            int stride = pixels.Width * 4;
            var image = BitmapSource.Create(pixels.Width, pixels.Height, 96, 96, PixelFormats.Bgra32, null,
                pixels.Data, stride * pixels.Height, stride);
            image.Freeze();
            return image;
        };
    }
}
