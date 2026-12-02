using Pixelbadger.Toolkit.Services.Audio.Spectral;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Pixelbadger.Toolkit.Components;

/// <summary>
/// The revealing spectrogram as pixels. Columns the playhead has passed show the spectrum, glowing briefly as they arrive; the
/// playhead column is a bright scanline; the rest is dark, waiting.
/// </summary>
public sealed class SpectrogramCanvas
{
    public static readonly PixelColor Unrevealed = new(10, 10, 16);
    public static readonly PixelColor Scanline = new(255, 252, 240);
    /// <summary>How far the playhead column is blended toward <see cref="Scanline"/>; enough to show even over silence.</summary>
    public const float ScanlineMix = 0.55f;
    public const float GlowBoost = 0.55f;
    public static readonly TimeSpan GlowDecay = TimeSpan.FromMilliseconds(350);

    private readonly PixelColor[] _colors;

    public SpectrogramCanvas(SpectralImage spectrum, TimeSpan length)
    {
        ArgumentNullException.ThrowIfNull(spectrum);
        Width = spectrum.Width;
        Height = spectrum.Height;
        Length = length;
        _colors = new PixelColor[Width * Height];
        for (var i = 0; i < _colors.Length; i++)
            _colors[i] = SpectralPalette.Color(spectrum.Level[i], spectrum.Warmth[i]);
    }

    public int Width { get; }

    public int Height { get; }

    public TimeSpan Length { get; }

    /// <summary>The fully revealed colour of a pixel.</summary>
    public PixelColor ColorAt(int x, int y) => _colors[y * Width + x];

    /// <summary>The frame at <paramref name="elapsed"/>; <paramref name="settled"/> shows every revealed column without glow or scanline.</summary>
    public PixelColor[] Frame(TimeSpan elapsed, bool settled = false)
    {
        var frame = new PixelColor[_colors.Length];
        var progress = Length <= TimeSpan.Zero ? 1.0 : Math.Clamp(elapsed / Length, 0.0, 1.0);
        var reveal = progress * Width;
        var head = (int)Math.Floor(reveal);
        for (var x = 0; x < Width; x++)
        {
            if (x < head || (settled && progress >= 1))
            {
                var gain = 1f;
                if (!settled)
                {
                    var age = elapsed - Length * ((x + 1.0) / Width);
                    gain += GlowBoost * (float)Math.Exp(-Math.Max(0, age / GlowDecay));
                }

                for (var y = 0; y < Height; y++)
                    frame[y * Width + x] = gain == 1f ? _colors[y * Width + x] : SpectralPalette.Scale(_colors[y * Width + x], gain);
            }
            else if (x == head && !settled)
            {
                for (var y = 0; y < Height; y++)
                    frame[y * Width + x] = SpectralPalette.Mix(_colors[y * Width + x], Scanline, ScanlineMix);
            }
            else
            {
                for (var y = 0; y < Height; y++)
                    frame[y * Width + x] = Unrevealed;
            }
        }

        return frame;
    }

    /// <summary>One terminal row (pixel rows 2r and 2r+1) as upper-half-block segments, runs of one style merged.</summary>
    public static IEnumerable<Segment> RowSegments(PixelColor[] frame, int width, int height, int row)
    {
        var top = 2 * row;
        var bottom = Math.Min(top + 1, height - 1);
        var x = 0;
        while (x < width)
        {
            var t = frame[top * width + x];
            var b = bottom == top ? Unrevealed : frame[bottom * width + x];
            var start = x;
            while (x < width && frame[top * width + x] == t && (bottom == top ? Unrevealed : frame[bottom * width + x]) == b) x++;
            yield return new Segment(new string('▀', x - start), new Style(new Color(t.R, t.G, t.B), new Color(b.R, b.G, b.B)));
        }
    }
}

/// <summary>A row of pre-built segments: a gutter label then one row of the canvas.</summary>
internal sealed class SegmentLine : IRenderable
{
    private readonly List<Segment> _segments;
    private readonly int _width;

    public SegmentLine(List<Segment> segments)
    {
        _segments = segments;
        _width = segments.Sum(s => s.CellCount());
    }

    public Measurement Measure(RenderOptions options, int maxWidth) => new(_width, _width);

    public IEnumerable<Segment> Render(RenderOptions options, int maxWidth) => _segments;
}
