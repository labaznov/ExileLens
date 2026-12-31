using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenCvSharp;
using Poe2Pricer.App;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;
using Poe2Pricer.Ui.Views;

// Start from a frame and let the normal stash reader choose the tab and placement.
internal static class StashCurrencyTests
{
    internal static async Task Run(Action<string, bool> check, string path, string folder)
    {
        using var pipeline = new Pipeline("data/catalog", "data/ui", new IconStore(folder, fetch: false));
        using var input = Cv2.ImRead(path);
        using var client = new Mat(input, new Rect(7, 6, input.Width - 7, input.Height - 6));
        using var frame = new GameCapture.Frame(new Mat(1440, 2560, MatType.CV_8UC3, Scalar.Black), new Box(0, 0, 2560, 1440));
        using (var target = new Mat(frame.Image, new Rect(0, 0, 870, 1155)))
            Cv2.Resize(client, target, target.Size(), 0, 0, InterpolationFlags.Area);

        var reader = pipeline.Stash;
        var found = reader.Locate(frame.Image);
        Console.WriteLine($"Currency score {reader.Locate(frame.Image, 0, "Orbs")?.AnchorScore:F3} accepted {found?.Kind}");
        check("ST2 §1 Detect ornate Currency from the picture alone", found is { Kind: "Orbs", Mode: UiMode.KeyboardMouse, OffsetX: 0, OffsetY: 0 });
        var expected = JsonNode.Parse(File.ReadAllText(path + ".json"))!;
        int[] counts = expected["Counts"]!.AsArray().Select(n => n!.GetValue<int>()).ToArray();
        var slots = found is null ? [] : reader.Read(frame.Image, found);
        var actual = slots.Select(s => s.Present && !s.Covered ? pipeline.Glyphs.Stash(frame.Image, s.Bounds) ?? -1 : 0).ToArray();
        Console.WriteLine($"Currency counts {string.Join(',', actual)}");
        foreach (var s in slots.Where(s => actual[s.Index] != counts[s.Index]))
            Console.WriteLine($"Currency different {s.Index} present={s.Present} covered={s.Covered} blue={s.Blue:F2} number={pipeline.Glyphs.Stash(frame.Image, s.Bounds)}");
        check("ST2 §2 Occupied and empty positions match", counts.SequenceEqual(actual));
        check("ST2 §2 A golden reflection cannot add a digit", actual.Length == 51 && actual[3] == counts[3]);
        check("ST2 §2 Dark currency and free slots keep their amounts", actual.Length == 51 &&
            actual[21] == counts[21] && actual[22] == counts[22] && actual[41] == counts[41] && actual[42] == counts[42]);
        foreach (int shift in new[] { -1, 1 })
        {
            using var shifted = new Mat(frame.Image.Size(), frame.Image.Type(), Scalar.Black);
            using (var from = new Mat(frame.Image, new Rect(2, 2, 866, 1100)))
            using (var to = new Mat(shifted, new Rect(2 + shift, 2 - shift, 866, 1100)))
                from.CopyTo(to);
            var tab = reader.Locate(shifted);
            int[] amounts = tab is null ? [] : reader.Read(shifted, tab).Select(s => s.Present && !s.Covered ? pipeline.Glyphs.Stash(shifted, s.Bounds) ?? -1 : 0).ToArray();
            Console.WriteLine($"Currency offset {shift} score {tab?.AnchorScore:F3} mismatches {string.Join(',', amounts.Select((n,i) => n == counts[i] ? null : i + "=" + n).Where(x => x != null))}");
            check($"ST2 §2 A {shift} pixel registration difference keeps every amount", counts.SequenceEqual(amounts));
        }
        var book = StashTotalsTests.Book(slots.Where(s => s.Name is not null).Select(s => (s.Name!, s.Name switch
        {
            "Divine Orb" => 1m,
            "Chaos Orb" => .10m,
            _ => .01m,
        })));
        var window = new StashGameWindow(pipeline);
        var context = new LookContext(RumourBook.LoadCached(folder), new Settings(), _ => { });
        var open = await window.LookAsync(frame, context);
        var picture = open is null ? null : await open.LabelAsync(frame, Task.FromResult(book), context);
        var footer = picture?.Marks?.SingleOrDefault();
        Console.WriteLine($"Currency labels {picture?.Labels.Length} footer {footer?.Caption}");
        check("ST2 §2 All fixed prices and the Divine stack get unit labels", picture is { Labels.Length: 29 } &&
            picture.Labels.Any(l => l.Bounds == slots[14].Bounds && l.Text == "1.00 div"));
        check("ST2 §2 Value of 29 priced stacks excludes six unknowns and shows both totals", footer?.Caption?.Replace(',', '.') is { } caption &&
            caption.Contains(expected["Total"]!.GetValue<string>()) && caption.Contains(expected["Above"]!.GetValue<string>()) && caption.Contains(Texts.Get("StashPartial")));

        if (open is not null && Environment.GetEnvironmentVariable("EXILE_CURRENCY_PREVIEW") is { Length: > 0 } preview &&
            Environment.GetEnvironmentVariable("EXILE_CURRENCY_BOOK") is { Length: > 0 } league)
        {
            var prices = new PriceBook(Path.GetFileName(league));
            foreach (var category in new[] { "Currency", "Fragments", "Runes", "Verisium" })
            {
                var response = JsonNode.Parse(File.ReadAllText(Path.Combine(league, category + ".json")))!;
                prices.AddExchange(JsonNode.Parse(response["Body"]!.GetValue<string>())!, category);
            }
            var result = await open.LabelAsync(frame, Task.FromResult(prices), context);
            Console.WriteLine($"Currency preview {result.Labels.Length} labels at {prices.ExaltedPerDivine} ex/div, {result.Marks?.SingleOrDefault()?.Caption}");
            var catalog = pipeline.Recognizer.Catalog.Items.ToDictionary(i => i.Id);
            ImageSource? Orb(string id) => LabelLayer.LoadImage(Path.GetFullPath(Path.Combine("data/catalog", catalog[id].Image)));
            var layer = new LabelLayer
            {
                Labels = [.. result.Labels, .. (result.Marks ?? [])],
                Origin = new System.Windows.Point(7, 6), PixelScale = 1.307,
                Divine = Orb("Divine_Orb"), Exalted = Orb("Exalted_Orb"), Chaos = Orb("Chaos_Orb"),
            };
            var panel = new Grid { Background = new ImageBrush(new BitmapImage(new Uri(Path.GetFullPath(path)))) };
            panel.Children.Add(layer);
            var size = new System.Windows.Size(input.Width, input.Height);
            panel.Measure(size);
            panel.Arrange(new System.Windows.Rect(size));
            var bitmap = new RenderTargetBitmap(input.Width, input.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(panel);
            WindowPicture.Save(bitmap, preview);
        }

        using var moved = new Mat(frame.Image.Size(), frame.Image.Type(), Scalar.Black);
        using (var from = new Mat(frame.Image, new Rect(0, 0, 870, 1100)))
        using (var to = new Mat(moved, new Rect(0, 47, 870, 1100)))
            from.CopyTo(to);
        check("ST2 §1 Folder placement follows the second row of tabs", reader.Locate(moved) is { Kind: "Orbs", OffsetY: 47 });
        using var changed = frame.Image.Clone();
        foreach (var slot in slots)
            Cv2.Rectangle(changed, slot.Bounds.Rect(), Scalar.Black, -1);
        using var small = new Mat();
        Cv2.Resize(changed, small, new Size(1920, 1080), 0, 0, InterpolationFlags.Area);
        using var scaled = GameView.Of(1920, 1080).Read(small);
        check("ST2 §3 Currency remains visible after changing the contents and scale", reader.Locate(scaled)?.Kind == "Orbs");

        using var patch = new Mat(moved, new Rect(40, 240, 820, 750));
        using var plain = Cv2.ImRead("data/ui/stash-orbs.png");
        using var blank = Cv2.ImRead("data/ui/stash-blank-keyboard.png");
        moved.SetTo(Scalar.Black);
        plain.CopyTo(patch);
        check("ST2 §3 Classic Currency remains supported", reader.Locate(moved) is { Kind: "Orbs", OffsetY: 0 });
        if (slots.Length == 51)
        {
            using var dark = new Mat(frame.Image, slots[21].Bounds.Rect());
            using var place = new Mat(moved, slots[21].Bounds.Rect());
            dark.CopyTo(place);
        }
        check("ST2 §3 Only the ornate layout accepts dark currency by its stack number",
            slots.Length == 51 && slots[21].Present && reader.Locate(moved) is { Kind: "Orbs" } classic &&
            !reader.Read(moved, classic)[21].Present);
        blank.CopyTo(patch);
        check("ST2 §3 Bare transition clears Currency without guessing", reader.Locate(moved) is null && reader.IsBlank(moved)
            && picture?.Next.Glance(moved, book, context) is Glance.Reread { ClearNow: true });
    }
}
