using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenCvSharp;
using Poe2Pricer.App;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Ui.ViewModels;
using Poe2Pricer.Ui.Views;

// The stash, its controls and the owner's Breach crop, all with local prices.
internal static class StashTotalsTests
{
    public static void Run(Action<string, bool> check)
    {
        using var folder = new TradeBoundaryTests.Folder();
        var file = Path.Combine(folder.Path, "settings.json");
        File.WriteAllText(file, "{}");
        var model = new MainViewModel(Settings.Load(file, out _), ["Standard"], RumourBook.LoadCached(folder.Path), store: s => s.Save(file));
        var window = new MainWindow(model, "");
        var settings = WindowPicture.Of(window, 0, 720);
        if (Environment.GetEnvironmentVariable("EXILE_STASH_PREVIEW") is { Length: > 0 } preview)
            WindowPicture.Save(settings, preview + "-settings.png");
        var field = window.FindName("stashAbove") as TextBox;
        check("ST1 §3 Old settings open with 5 ex per item", field is { Text: "5", ActualWidth: > 32 });
        field?.SetCurrentValue(TextBox.TextProperty, "7,25");
        check("ST1 §3 A decimal comma survives a save", model.Settings.Save() && JsonNode.Parse(File.ReadAllText(file))!["stashAboveExalted"]?.GetValue<decimal>() == 7.25m);
        var kept = File.ReadAllText(file);
        foreach (var invalid in new[] { "-0.04", "bad", "" })
        {
            field?.SetCurrentValue(TextBox.TextProperty, invalid);
            check($"ST1 §3 Invalid '{invalid}' cannot overwrite the threshold", !model.Settings.Save() && File.ReadAllText(file) == kept);
        }
        foreach (var key in new[] { "StashAbove", "TipStashAbove", "InvalidStashAbove", "StashTotal", "StashPartial" })
            check($"ST1 §3 {key} has three translations", Texts.Has(key) && Texts.Languages.Select(l => Texts.In(l, key)).Distinct().Count() == 3);

        Arithmetic(check);
        Digits(check);
        Orbs(check);
        if (Environment.GetEnvironmentVariable("EXILE_CURRENCY_SAMPLE") is { Length: > 0 } currency)
            StashCurrencyTests.Run(check, currency, folder.Path).WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
        if (Environment.GetEnvironmentVariable("EXILE_STASH_SAMPLE") is { Length: > 0 } path)
            Breach(check, path, folder.Path).WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
    }

    private static void Arithmetic(Action<string, bool> check)
    {
        var book = Book([("Equal", .05m), ("Cheap", .001m), ("More", .05001m), ("Orb", 1.777m)]);
        var tab = new StashTabWindow("Orbs", UiMode.Controller, 298, 55, .97);
        var item = new StashSlot(7, "Equal", new Box(500, 970, 70, 70), true, .75, Count: 3);
        StashSlot[] slots = [item, item with { Name = "Cheap", Count = 2000 }, item with { Name = "More", Count = 1000 }];
        string? Value(decimal limit, params StashSlot[] group) => StashTotals.Footer(group, book, limit, tab)?.Caption?.Replace(',', '.');
        check("ST1 §2 Equality and a large cheap stack are excluded, 5.001 ex qualifies", Value(5, slots) is { } both && both.Contains("52.16 div") && both.Contains("50.01 div"));
        check("ST1 §2 Only the final amount is rounded", Value(7.5m, item with { Name = "Orb" })?.Contains("5.33 div") == true);
        check("ST1 §2 Above a changed cutoff nothing can qualify", Value(5.001m, slots)?.Contains("0.00 div") == true);
        check("ST1 §2 Zero counts all positively priced stacks", Value(0, slots)?.Split("52.16 div").Length == 3);
        check("ST1 §4 Empty tab shows two zeros", Value(5, item with { Present = false })?.Split("0.00 div").Length == 3);
        check("ST1 §4 A switch between tabs removes the footer", Value(5) is null);
        check("ST1 §4 Covered or unreadable stacks alone are not worth a false zero", Value(5, item with { Count = null }, item with { Covered = true }) is null);
        check("ST1 §1 Only known visible amounts contribute to a partial value", Value(5, item, item with { Count = null }, item with { Covered = true }, item with { Name = null }, item with { Name = "Missing" }) is { } partial && partial.Contains("0.15 div") && partial.Contains(Texts.Get("StashPartial")));
        check("ST1 §4 Controller offset follows the tab", StashTotals.Footer(slots, book, 5, tab) is { Bounds.Right: > 1118, Bounds.Y: > 1040 });
        var footer = StashTotals.Footer(slots, book, 5, tab)!;
        var layer = new LabelLayer { Labels = [footer], Origin = new System.Windows.Point(-footer.Bounds.X, -footer.Bounds.Y) };
        var size = new System.Windows.Size(footer.Bounds.Width, footer.Bounds.Height);
        layer.Measure(size);
        layer.Arrange(new System.Windows.Rect(size));
        var bitmap = new RenderTargetBitmap(footer.Bounds.Width, footer.Bounds.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(layer);
        var pixels = new byte[bitmap.PixelWidth * 4 * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        int row = bitmap.PixelWidth * 4 * 15;
        check("ST1 §4 The rendered plate hugs the right edge", pixels[row + 15] == 0 && pixels[row + bitmap.PixelWidth * 4 - 15 * 4 + 3] > 0);
    }

    private static void Digits(Action<string, bool> check)
    {
        using var glyphs = new NumberGlyphs("data/ui");
        foreach (var number in new[] { "342", "5000", "12035", "1", "2796" })
        {
            using var cell = new Mat(70, 70, MatType.CV_8UC3, Scalar.Black);
            int x = 6;
            foreach (var digit in number)
            {
                using var glyph = Cv2.ImRead($"data/ui/glyphs/{digit}.png");
                using var target = new Mat(cell, new Rect(x, 6, 10, 17));
                Cv2.Resize(glyph, target, target.Size(), 0, 0, InterpolationFlags.Area);
                x += 11;
            }
            int? amount = glyphs.Stash(cell, new Box(0, 0, 70, 70));
            Console.WriteLine($"Glyph {number} seen {amount}");
            check($"ST1 §1 Reads {number} without the Ritual cap", amount == int.Parse(number));
        }
    }

    private static void Orbs(Action<string, bool> check)
    {
        using var glyphs = new NumberGlyphs("data/ui");
        using var crop = Cv2.ImRead("data/guide/stash.png");
        using var panel = new Mat();
        Cv2.Resize(crop, panel, new Size(1144, 1162), 0, 0, InterpolationFlags.Linear);
        var tab = new StashTabWindow("Orbs", UiMode.Controller, 249, -61, .97);
        var slots = new StashTabReader("data/ui").Read(panel, tab);
        int[] counts = [125, 56, 14, 217, 180, 39, 43, 17, 7, 69, 30, 46, 24, 2, 978, 57, 137, 18, 12, 0, 0, 10, 53, 73, 320, 64, 7, 11, 144, 609, 51, 1, 0, 4, 7, 4, 0, 2];
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var values = slots.Take(counts.Length).Select(s => glyphs.Stash(panel, s.Bounds) ?? 0).ToArray();
        Console.WriteLine($"Time for 38 slots {watch.Elapsed.TotalMilliseconds} ms");
        Console.WriteLine($"Orbs {string.Join(',', values)}");
        // 82 slots on Essence, the largest supported layout.
        using var large = new Mat();
        Cv2.Repeat(panel, 1, 3, large);
        var full = Enumerable.Range(0, 82).Select(i => slots[i % counts.Length].Bounds with
        {
            X = slots[i % counts.Length].Bounds.X + i / counts.Length * panel.Width,
        }).ToArray();
        foreach (var box in full)
            glyphs.Stash(large, box);
        watch.Restart();
        for (int pass = 0; pass < 5; pass++)
            foreach (var box in full)
                glyphs.Stash(large, box);
        Console.WriteLine($"Time per repeat {watch.Elapsed.TotalMilliseconds / 5} ms");
        check("ST1 §4 Repeated stationary counts stay inside the 50 ms scan interval", watch.Elapsed < TimeSpan.FromMilliseconds(250));
        using var cleared = panel.Clone();
        Cv2.Rectangle(cleared, slots[0].Bounds.Rect(), new Scalar(43, 3, 3), -1);
        check("ST1 §4 A vanished number cannot reuse a previous stack", glyphs.Stash(cleared, slots[0].Bounds) is null && glyphs.Stash(panel, slots[0].Bounds) == 125);

        if (Environment.GetEnvironmentVariable("EXILE_STASH_IDOLS") is { Length: > 0 } path)
        {
            using var input = Cv2.ImRead(path);
            using var sold = GameView.Of(input.Width, input.Height).Read(input);
            var reader = new StashTabReader("data/ui");
            var idols = reader.Read(sold, reader.Locate(sold)!).Where(s => s.Present).Select(s => glyphs.Stash(sold, s.Bounds) ?? 0).ToArray();
            Console.WriteLine($"Idols {string.Join(',', idols)}");
            check("ST1 §1 All ten stacks on a clean capture of Idols", idols.SequenceEqual(JsonNode.Parse(File.ReadAllText(path + ".json"))!.AsArray().Select(n => n!.GetValue<int>())));
        }
        check("ST1 §1 Currency counts include all three digits on the controller guide", values.SequenceEqual(counts));
    }

    internal static PriceBook Book(IEnumerable<(string Name, decimal Value)> quotes)
    {
        var items = new JsonArray();
        var lines = new JsonArray();
        foreach (var (name, value) in quotes)
        {
            items.Add(new JsonObject { ["id"] = name, ["name"] = name });
            lines.Add(new JsonObject { ["id"] = name, ["primaryValue"] = value });
        }
        var book = new PriceBook("Standard");
        var json = JsonNode.Parse("""{"core":{"primary":"divine","rates":{"exalted":100,"chaos":13}}}""")!;
        json["items"] = items;
        json["lines"] = lines;
        book.AddExchange(json, "Currency");
        return book;
    }

    private static async Task Breach(Action<string, bool> check, string path, string folder)
    {
        using var pipeline = new Pipeline("data/catalog", "data/ui", new IconStore(folder, fetch: false));
        using var crop = Cv2.ImRead(path);
        using var frame = new GameCapture.Frame(new Mat(1440, 2560, MatType.CV_8UC3, Scalar.Black), new Box(0, 0, 2560, 1440));
        // Undo the crop and scale using the four row centres and 90 px slot pitch.
        using (var target = new Mat(frame.Image, new Rect(3, 0, 878, 1030)))
            Cv2.Resize(crop, target, target.Size(), 0, 0, InterpolationFlags.Area);
        var tab = pipeline.Stash.Locate(frame.Image);
        Console.WriteLine($"Breach {tab}");
        if (tab is not { Kind: "Breach" })
            throw new InvalidDataException("Breach crop is outside its layout");
        var slots = pipeline.Stash.Read(frame.Image, tab);
        var expected = JsonNode.Parse(File.ReadAllText(path + ".json"))!;
        int[] counts = expected["Counts"]!.AsArray().Select(n => n!.GetValue<int>()).ToArray();
        decimal[] prices = expected["Prices"]!.AsArray().Select(n => n!.GetValue<decimal>()).ToArray();
        var seen = slots.Select(s => s.Present ? pipeline.Glyphs.Stash(frame.Image, s.Bounds) ?? -1 : 0).ToArray();
        Console.WriteLine($"Counts {string.Join(',', seen)} occupied {string.Join(',', slots.Where(s => s.Present).Select(s => s.Index))} covered {string.Join(',', slots.Where(s => s.Covered).Select(s => s.Index))}");
        check("ST1 §1 All 21 stacks and 8 empty slots match the screenshot", counts.SequenceEqual(seen));
        var book = Book(slots.Where(s => prices[s.Index] > 0).Select(s => (s.Name!, prices[s.Index] / 100)));
        // The photographed overlay itself covers the bottom strip in 14 slots.
        // Supply plain blue ground there just as in an overlay-free capture.
        foreach (var s in slots.Where(s => s.Present))
            Cv2.Rectangle(frame.Image, new Rect(s.Bounds.X + 5, s.Bounds.Bottom - 11, 60, 6), new Scalar(43, 3, 3), -1);
        var context = new LookContext(RumourBook.LoadCached(folder), new Settings { PriceUnit = "chaos", FloorValue = 5000 }, _ => { });
        var open = (await new StashGameWindow(pipeline).LookAsync(frame, context))!;
        var picture = await open.LabelAsync(frame, Task.FromResult(book), context);
        var summary = picture.Marks?.SingleOrDefault();
        Console.WriteLine($"Summary {summary?.Caption}");
        if (Environment.GetEnvironmentVariable("EXILE_STASH_PREVIEW") is { Length: > 0 } preview && summary is not null)
        {
            var image = new BitmapImage(new Uri(Path.GetFullPath(path)));
            var layer = new LabelLayer { Labels = [summary], Origin = new System.Windows.Point(-4, 0), PixelScale = 1.305 };
            var panel = new Grid { Background = new ImageBrush(image) };
            panel.Children.Add(layer);
            var size = new System.Windows.Size(crop.Width, crop.Height);
            panel.Measure(size);
            panel.Arrange(new System.Windows.Rect(size));
            var bitmap = new RenderTargetBitmap(crop.Width, crop.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(panel);
            WindowPicture.Save(bitmap, preview + ".png");
        }
        check("ST1 §2 Totals ignore the label floor and unit at 100 ex per div", summary?.Caption?.Replace(',', '.') is { } text && text.Contains(expected["Total"]!.GetValue<string>()) && text.Contains(expected["Above"]!.GetValue<string>()));
        check("ST1 §4 The footer is on the bottom right and keeps the individual labels", picture.Labels.Length == 21 && summary is { AlignRight: true, Bounds.Right: > 820, Bounds.Bottom: <= 1010 } && slots.All(s => s.Bounds.Bottom < summary.Bounds.Y));
        using var source = new Mat(frame.Image, new Rect(slots[8].Bounds.X, slots[8].Bounds.Y, 24, 24));
        using var destination = new Mat(frame.Image, new Rect(slots[3].Bounds.X, slots[3].Bounds.Y, 24, 24));
        source.CopyTo(destination);
        var follow = (await picture.Next.FollowAsync(frame, context))!;
        var next = await follow.LabelAsync(frame, Task.FromResult(book), context);
        check("ST1 §4 Changing a single quantity refreshes the sum", next.Marks?.Single().Caption?.Replace(',', '.').Contains(expected["Next"]!.GetValue<string>()) == true && picture.Labels.SequenceEqual(next.Labels));
    }
}
