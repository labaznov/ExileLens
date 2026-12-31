using OpenCvSharp;

namespace Poe2Pricer.Core;

// Matches the white strokes and their dark outline. Bright orb art often touches
// the number, so its connected components are not reliable digit boundaries.
internal sealed class StashNumbers
{
    private const int Width = 70;
    private const int Height = 34;
    private readonly Shape[] shapes;
    // At most one tab's worth of recent readings. Compare the entire input
    // for the number, including the space where another digit could appear.
    private readonly Dictionary<Box, (Vec3b[] Pixels, int? Count)> recent = [];

    // Only the pixels within one pixel of a stroke take part in the correlation.
    private sealed record Shape(int Digit, int Width, int Height, double Scale, int[] Offsets, int[] Values, double Norm);

    public StashNumbers(IEnumerable<(string Char, Mat Picture)> templates)
    {
        using var kernel = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(3, 3));
        var list = new List<Shape>();
        foreach (var (symbol, picture) in templates.Where(t => char.IsAsciiDigit(t.Char[0])))
        foreach (double scale in new[] { .84, .9, .95, 1, 1.1, 1.2, 1.3 })
        {
            using var fitted = new Mat();
            using var mask = new Mat();
            Cv2.Resize(picture, fitted, new Size(), scale, scale, InterpolationFlags.Cubic);
            Cv2.Threshold(fitted, mask, 96, 255, ThresholdTypes.Binary);
            Cv2.Dilate(mask, mask, kernel);
            var offsets = new List<int>();
            var values = new List<int>();
            for (int y = 0; y < fitted.Height; y++)
            for (int x = 0; x < fitted.Width; x++)
                if (mask.At<byte>(y, x) != 0)
                {
                    offsets.Add(y * Width + x);
                    values.Add(fitted.At<byte>(y, x));
                }
            int sum = values.Sum();
            int[] centred = values.Select(v => v * values.Count - sum).ToArray();
            list.Add(new(symbol[0] - '0', fitted.Width, fitted.Height, scale, offsets.ToArray(), centred,
                Math.Sqrt(centred.Sum(v => (double)v * v))));
        }
        shapes = list.ToArray();
    }

    internal int? Read(Mat frame, Box cell)
    {
        if (cell.Width < 32 || cell.Height < Height || cell.X < 0 || cell.Y < 0 || cell.Right > frame.Width || cell.Bottom > frame.Height)
            return null;
        using var crop = new Mat(frame, new Rect(cell.X, cell.Y, Math.Min(cell.Width, Width), Height));
        crop.GetArray(out Vec3b[] sample);
        lock (recent)
            if (recent.TryGetValue(cell, out var saved) && sample.AsSpan().SequenceEqual(saved.Pixels))
                return saved.Count;
        var count = Recognise(crop);
        lock (recent)
        {
            if (recent.Count >= 96 && !recent.ContainsKey(cell))
                recent.Clear();
            recent[cell] = (sample, count);
        }
        return count;
    }

    private int? Recognise(Mat crop)
    {
        using var gray = new Mat();
        Cv2.CvtColor(crop, gray, ColorConversionCodes.BGR2GRAY);
        using var blur = new Mat();
        using var ink = new Mat();
        Cv2.GaussianBlur(gray, blur, new Size(7, 7), 1.85);
        Cv2.AddWeighted(gray, 1.35, blur, -1.15, 54, ink);
        if (gray.Width < Width)
            Cv2.CopyMakeBorder(ink, ink, 0, 0, 0, Width - gray.Width, BorderTypes.Constant);
        ink.GetArray(out byte[] pixels);
        int width = gray.Width;
        int count = 0, right = 0, top = 0;
        double scale = 0;
        while (right < width - 5)
        {
            double best = 0;
            Shape? match = null;
            int left = 0, row = 0;
            foreach (var shape in shapes)
            {
                if (right > 0 && Math.Abs(scale - shape.Scale) > .16)
                    continue;
                int start = right == 0 ? 3 : right - 3;
                int end = Math.Min(width - shape.Width, right == 0 ? 9 : right + 2);
                for (int y = right == 0 ? 2 : Math.Max(1, top - 2); y <= Math.Min(Height - shape.Height, right == 0 ? 9 : top + 2); y++)
                for (int x = start; x <= end; x++)
                {
                    double score = Score(shape, pixels, y * Width + x);
                    if (score > best)
                        (best, match, left, row) = (score, shape, x, y);
                }
            }
            if (match is null || best < (match.Digit == 1 ? .68 : right == 0 ? .64 : .56))
                break;
            if (!White(crop, match, left, row))
                break;
            if (count == 0 && match.Digit == 0 || count >= 100000)
                return null;
            if (right == 0)
                (top, scale) = (row, match.Scale);
            count = 10 * count + match.Digit;
            right = left + match.Width;
        }
        return count == 0 ? null : count;
    }

    // A coloured highlight can resemble another digit in grayscale. Require
    // neutral white ink on the strokes, allowing for antialiasing and resizing.
    private static bool White(Mat crop, Shape shape, int left, int top)
    {
        int strokes = 0, white = 0;
        for (int i = 0; i < shape.Offsets.Length; i++)
        {
            if (shape.Values[i] <= 0)
                continue;
            strokes++;
            int offset = shape.Offsets[i];
            var pixel = crop.At<Vec3b>(top + offset / Width, left + offset % Width);
            int min = Math.Min(pixel.Item0, Math.Min(pixel.Item1, pixel.Item2));
            int max = Math.Max(pixel.Item0, Math.Max(pixel.Item1, pixel.Item2));
            if (min >= 175 && max - min <= Tuning.Stash.TextTint)
                white++;
        }
        return white * 5 >= strokes;
    }

    // The full first read is latency-sensitive even before tiered compilation warms up.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
    private static double Score(Shape shape, byte[] pixels, int start)
    {
        int sum = 0, square = 0;
        long product = 0;
        var offsets = shape.Offsets;
        var values = shape.Values;
        for (int i = 0; i < offsets.Length; i++)
        {
            int pixel = pixels[start + offsets[i]];
            sum += pixel;
            square += pixel * pixel;
            product += pixel * values[i];
        }
        double variance = square - (double)sum * sum / offsets.Length;
        return product > 0 && variance > offsets.Length * 20 * 20 ? product / (shape.Norm * Math.Sqrt(variance)) : 0;
    }
}
