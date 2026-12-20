using System.Numerics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Memory;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Sws2Cs2Menus.Services;

/// <summary>Encode a Workshop screenshot for the plain Label and Panel elements supported by custom_hud_layout.</summary>
internal sealed record WorkshopThumbnail(string[] Colors, string[][] Rows, string[] Backgrounds)
{
    public const int Width = 128;
    public const int Height = 72;
    public const int Masks = 4;
    public const int Bands = 6;
    public const int Layers = Masks * Bands;
    public const int RowsPerBand = Height / (2 * Bands);
    // One bit per quadrant in reading order, with a non-breaking space for a transparent cell.
    private const string Quadrants = "\u00a0▘▝▀▖▌▞▛▗▚▐▜▄▙▟█";
    private static readonly DecoderOptions Options = CreateOptions();

    private static DecoderOptions CreateOptions()
    {
        var config = SixLabors.ImageSharp.Configuration.Default.Clone();
        config.MaxDegreeOfParallelism = 1;
        config.MemoryAllocator = MemoryAllocator.Create(new MemoryAllocatorOptions
        {
            MaximumPoolSizeMegabytes = 8,
            AllocationLimitMegabytes = 64
        });
        return new DecoderOptions { Configuration = config, SkipMetadata = true, MaxFrames = 1 };
    }

    public static WorkshopThumbnail Decode(byte[] bytes)
    {
        var info = Image.Identify(Options, bytes);
        if (info.Metadata.DecodedImageFormat?.Name.ToUpperInvariant() is not ("JPEG" or "PNG" or "WEBP")
            || info.Width is <= 0 or > 8192 || info.Height is <= 0 or > 8192
            || (long)info.Width * info.Height > 12_000_000)
            throw new InvalidDataException("Unsupported Workshop preview format or dimensions.");

        using var image = Image.Load<Rgb24>(Options, bytes);
        // Crop before scaling to avoid allocating a very wide/tall intermediate image.
        var w = Math.Max(1, Math.Min(image.Width, image.Height * Width / Height));
        var h = Math.Max(1, Math.Min(image.Height, image.Width * Height / Width));
        image.Mutate(x => x.Crop(new Rectangle((image.Width - w) / 2, (image.Height - h) / 2, w, h))
            .Resize(Width, Height, KnownResamplers.Lanczos3)
            .GaussianSharpen(0.45f).Contrast(1.03f).Saturate(1.2f));
        var pixels = new Rgb24[Width * Height];
        image.CopyPixelDataTo(pixels);

        var colors = new string[Layers];
        var rows = new string[Layers][];
        var backgrounds = new string[Bands];
        for (var band = 0; band < Bands; band++)
        {
            var start = band * RowsPerBand * 2 * Width;
            var region = pixels[start..(start + RowsPerBand * 2 * Width)];
            var palette = FitColors(region);
            var shades = Composite(palette);
            var indices = region.Select(p => Coverage[Closest(p, shades)]).ToArray();
            backgrounds[band] = "sw-bg-" + Hex(palette[0]);
            for (var mask = 0; mask < Masks; mask++)
            {
                var layer = band * Masks + mask;
                var flag = 1 << mask;
                colors[layer] = "sw-rgb-" + Hex(palette[mask + 1]);
                rows[layer] = new string[RowsPerBand];
                for (var row = 0; row < RowsPerBand; row++)
                {
                    var cells = new char[Width / 2];
                    for (var x = 0; x < Width; x += 2)
                    {
                        var offset = row * 2 * Width + x;
                        var bits = ((indices[offset] & flag) != 0 ? 1 : 0)
                            | ((indices[offset + 1] & flag) != 0 ? 2 : 0)
                            | ((indices[offset + Width] & flag) != 0 ? 4 : 0)
                            | ((indices[offset + Width + 1] & flag) != 0 ? 8 : 0);
                        cells[x / 2] = Quadrants[bits];
                    }
                    rows[layer][row] = new string(cells).TrimEnd(Quadrants[0]);
                }
            }
        }
        return new WorkshopThumbnail(colors, rows, backgrounds);
    }

    private static string Hex(Rgb24 p) => $"{p.R:x2}{p.G:x2}{p.B:x2}";

    // Each pixel has a background or one opaque foreground (bits 0/1), followed by
    // optional half- and third-opacity overlays (bits 2/3). The order matches the XML.
    private static readonly int[] Coverage = [0, 1, 2, 4, 5, 6, 8, 9, 10, 12, 13, 14];

    private static Rgb24[] Composite(Rgb24[] colors)
    {
        var shades = new Rgb24[Coverage.Length];
        for (var i = 0; i < shades.Length; i++)
        {
            var bits = Coverage[i];
            var rgb = ToVector(colors[bits & 3]);
            if ((bits & 4) != 0) rgb = Vector3.Lerp(rgb, ToVector(colors[3]), 0.5f);
            if ((bits & 8) != 0) rgb = Vector3.Lerp(rgb, ToVector(colors[4]), 1f / 3);
            shades[i] = ToColor(rgb);
        }
        return shades;
    }

    private static Vector3 ToVector(Rgb24 p) => new(p.R, p.G, p.B);

    private static Rgb24 ToColor(Vector3 v)
    {
        static byte Channel(float x) => (byte)Math.Clamp(MathF.Round(x), 0, 255);
        return new Rgb24(Channel(v.X), Channel(v.Y), Channel(v.Z));
    }

    // Fit the colors that actually appear after blending. Try several choices of overlay
    // colors so a small bright landmark can remain visible against a neutral background.
    private static Rgb24[] FitColors(Rgb24[] pixels)
    {
        var seeds = MakePalette(pixels);
        var best = seeds;
        long bestError = long.MaxValue;
        foreach (var (half, third) in new[] { (0, 4), (1, 0), (3, 2), (4, 3), (0, 1), (3, 4), (2, 0), (1, 2) })
        {
            var colors = seeds.Where((_, i) => i != half && i != third).Append(seeds[half]).Append(seeds[third]).ToArray();
            var residuals = new Vector3[Coverage.Length];
            var counts = new int[Coverage.Length];
            for (var pass = 0; pass < 6; pass++)
            {
                var shades = Composite(colors);
                Array.Clear(residuals);
                Array.Clear(counts);
                long error = 0;
                foreach (var pixel in pixels)
                {
                    var index = Closest(pixel, shades);
                    counts[index]++;
                    residuals[index] += ToVector(pixel) - ToVector(shades[index]);
                    error += Distance(pixel, shades[index]);
                }
                if (error < bestError)
                {
                    bestError = error;
                    best = colors.ToArray();
                }
                if (error == 0) return best;

                // Least-squares correction for each layer, weighted by its opacity.
                var changed = false;
                for (var layer = 0; layer < colors.Length; layer++)
                {
                    var delta = Vector3.Zero;
                    var weight = 0f;
                    for (var i = 0; i < Coverage.Length; i++)
                    {
                        var bits = Coverage[i];
                        var a = (bits & 4) == 0 ? 0f : 0.5f;
                        var b = (bits & 8) == 0 ? 0f : 1f / 3;
                        var contribution = layer == 4 ? b : layer == 3 ? a * (1 - b)
                            : layer == (bits & 3) ? (1 - a) * (1 - b) : 0f;
                        delta += contribution * residuals[i];
                        weight += contribution * contribution * counts[i];
                    }
                    if (weight == 0) continue;
                    var target = ToColor(ToVector(colors[layer]) + delta * (0.65f / weight));
                    var next = CssPalette[Closest(target, CssPalette)];
                    changed |= next != colors[layer];
                    colors[layer] = next;
                }
                if (!changed) break;
            }
        }
        return best;
    }

    // Keep small, contrasting map features even when the background occupies most of the image.
    private static Rgb24[] MakePalette(Rgb24[] pixels)
    {
        static Rgb24 Mean(IEnumerable<Rgb24> colors)
        {
            int r = 0, g = 0, b = 0, count = 0;
            foreach (var color in colors)
            {
                r += color.R;
                g += color.G;
                b += color.B;
                count++;
            }
            return new Rgb24((byte)(r / count), (byte)(g / count), (byte)(b / count));
        }

        var palette = new Rgb24[Masks + 1];
        palette[0] = Mean(pixels);
        var distances = Enumerable.Repeat(int.MaxValue, pixels.Length).ToArray();
        for (var i = 1; i < palette.Length; i++)
        {
            var furthest = 0;
            for (var j = 0; j < pixels.Length; j++)
            {
                distances[j] = Math.Min(distances[j], Distance(pixels[j], palette[i - 1]));
                if (distances[j] > distances[furthest]) furthest = j;
            }
            palette[i] = pixels[furthest];
        }
        for (var pass = 0; pass < 6; pass++)
        {
            foreach (var group in pixels.GroupBy(p => Closest(p, palette)))
                palette[group.Key] = Mean(group);
        }
        return palette.Select(p => CssPalette[Closest(p, CssPalette)]).ToArray();
    }

    private static int Distance(Rgb24 a, Rgb24 b)
    {
        var r = a.R - b.R;
        var g = a.G - b.G;
        var bDiff = a.B - b.B;
        return r * r + g * g + bDiff * bDiff;
    }

    // Include finer steps near gray to preserve the cool and warm tones in concrete, sand and sky.
    private static readonly Rgb24[] CssPalette = (
        from r in Enumerable.Range(0, 9)
        from g in Enumerable.Range(0, 9)
        from b in Enumerable.Range(0, 9)
        select new Rgb24((byte)(r * 255 / 8), (byte)(g * 255 / 8), (byte)(b * 255 / 8)))
        .Concat(from g in Enumerable.Range(1, 31)
                from r in Enumerable.Range(g - 2, 5)
                from b in Enumerable.Range(g - 2, 5)
                select new Rgb24((byte)Math.Clamp(r * 8, 0, 255), (byte)(g * 8), (byte)Math.Clamp(b * 8, 0, 255)))
        .Distinct().ToArray();

    private static int Closest(Rgb24 p, Rgb24[] palette)
    {
        var best = 0;
        var distance = int.MaxValue;
        for (var i = 0; i < palette.Length; i++)
        {
            var d = Distance(p, palette[i]);
            if (d >= distance) continue;
            distance = d;
            best = i;
        }
        return best;
    }
}
