using Pixelbadger.Toolkit.Services.Audio;
using Pixelbadger.Toolkit.Services.Audio.Spectral;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Pixelbadger.Toolkit.Components;

/// <summary>
/// Spectre.Console live view: the spectrogram paints itself left to right in time with the sound, over a braille oscilloscope
/// of what is playing now. The finished picture stays on screen when playback ends.
/// </summary>
public sealed class LiveSpectrogramView : ISpectrogramPlaybackView
{
    internal const int ScopeRows = 3;
    // Columns: panel borders plus one spare so the frame never touches the last column. Rows: panel borders, the scope, the progress bar and the title line, plus one line so the prompt does not scroll the frame.
    internal const int ChromeRows = 2 + ScopeRows + 2 + 1;
    private const int WindowFrames = 960;
    private const string Frame = "grey50";
    private const string Label = "grey62";

    private readonly IAnsiConsole _console;
    private readonly TimeSpan _refreshInterval;
    private readonly object _gate = new();
    private readonly float[] _left = new float[WindowFrames];
    private readonly float[] _right = new float[WindowFrames];
    private readonly ScopeAutoGain _gain = new();
    private int _count;
    private TimeSpan _elapsed;
    private SpectrogramPlaybackInfo? _info;
    private SpectrogramCanvas? _canvas;
    private string[] _labels = [];
    private CancellationTokenSource? _cts;
    private Task? _task;
    private bool _finished;
    private bool _settled;

    public LiveSpectrogramView(IAnsiConsole console, TimeSpan? refreshInterval = null)
    {
        ArgumentNullException.ThrowIfNull(console);
        _console = console;
        _refreshInterval = refreshInterval ?? TimeSpan.FromMilliseconds(33);
    }

    /// <summary>The canvas sized at Start, for tests.</summary>
    internal SpectrogramCanvas? Canvas => _canvas;

    public void Start(SpectrogramPlaybackInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (_task is not null || _finished) return;
        _info = info;

        var gutter = Gutter(info.Range);
        var (cols, pixelRows) = Layout(_console.Profile.Width, _console.Profile.Height, gutter, info.Aspect);
        _canvas = new SpectrogramCanvas(SpectrogramAnalyzer.Analyze(info.Audio, cols, pixelRows, info.Range), info.Audio.Duration);
        _labels = Labels(info.Range, pixelRows / 2, gutter);

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _task = Task.Run(() => RunLive(token));
    }

    /// <summary>
    /// Canvas size in columns and pixel rows (two per terminal row) for a console, leaving room for the gutter and chrome. A painted
    /// file's aspect is kept (pixels are about square); other audio fills the space.
    /// </summary>
    internal static (int Columns, int PixelRows) Layout(int consoleWidth, int consoleHeight, int gutter, double? aspect)
    {
        var maxCols = Math.Max(8, consoleWidth - 3 - gutter);
        var maxPixelRows = Math.Max(4, (consoleHeight - ChromeRows) * 2);
        if (aspect is not { } a || a <= 0)
            return (maxCols, maxPixelRows);

        var cols = Math.Min(maxCols, (int)Math.Round(maxPixelRows * a));
        var rows = Math.Min(maxPixelRows, (int)Math.Round(cols / a));
        rows += rows % 2;
        return (Math.Max(8, cols), Math.Clamp(rows, 4, maxPixelRows + maxPixelRows % 2));
    }

    /// <summary>Label column width: the longest label plus a space.</summary>
    internal static int Gutter(SpectrumRange range) =>
        new[] { range.HighHz, (range.LowHz + range.HighHz) / 2, range.LowHz }.Max(hz => SpectrumRange.Hz(hz).Length) + 1;

    /// <summary>Right-aligned frequency labels for each terminal row: the band's top edge, its middle and its bottom edge; blank elsewhere.</summary>
    internal static string[] Labels(SpectrumRange range, int terminalRows, int gutter)
    {
        var labels = Enumerable.Repeat(new string(' ', gutter), terminalRows).ToArray();
        if (terminalRows == 0) return labels;
        string Pad(double hz) => (SpectrumRange.Hz(hz) + " ").PadLeft(gutter);
        labels[0] = Pad(range.HighHz);
        if (terminalRows >= 5)
            labels[terminalRows / 2] = Pad((range.LowHz + range.HighHz) / 2);
        if (terminalRows >= 2)
            labels[terminalRows - 1] = Pad(range.LowHz);
        return labels;
    }

    public void Update(ReadOnlySpan<float> left, ReadOnlySpan<float> right, TimeSpan elapsed)
    {
        var n = Math.Min(left.Length, right.Length);
        lock (_gate)
        {
            _elapsed = elapsed;
            if (n == 0) return;
            if (n >= WindowFrames)
            {
                left.Slice(n - WindowFrames, WindowFrames).CopyTo(_left);
                right.Slice(n - WindowFrames, WindowFrames).CopyTo(_right);
                _count = WindowFrames;
            }
            else
            {
                var keep = Math.Min(_count, WindowFrames - n);
                Array.Copy(_left, _count - keep, _left, 0, keep);
                Array.Copy(_right, _count - keep, _right, 0, keep);
                left[..n].CopyTo(_left.AsSpan(keep));
                right[..n].CopyTo(_right.AsSpan(keep));
                _count = keep + n;
            }

            _gain.Observe(ScopeAutoGain.Peak(_left.AsSpan(0, _count), _right.AsSpan(0, _count)), n);
        }
    }

    public void Finish(TimeSpan elapsed)
    {
        lock (_gate)
            _elapsed = elapsed;
        if (!Teardown()) return;
        Print($"Revealed '{_info?.Path}' ({MidiPlaybackTime.Format(elapsed)})");
    }

    public void Stop(TimeSpan elapsed)
    {
        if (!Teardown()) return;
        Print($"Stopped at {MidiPlaybackTime.Format(elapsed)}");
    }

    public void Dispose() => Teardown();

    private bool Teardown()
    {
        if (_finished) return false;
        _finished = true;
        _cts?.Cancel();
        try
        {
            _task?.Wait();
        }
        catch (AggregateException)
        {
        }

        _cts?.Dispose();
        return _info is not null;
    }

    private void Print(string line)
    {
        var writer = _console.Profile.Out.Writer;
        writer.Write(line + Environment.NewLine);
        writer.Flush();
    }

    private void RunLive(CancellationToken token)
    {
        _console.Live(Build()).AutoClear(false).Overflow(VerticalOverflow.Crop).Cropping(VerticalOverflowCropping.Bottom)
            .Start(ctx =>
            {
                ctx.Refresh();
                while (!token.IsCancellationRequested)
                {
                    token.WaitHandle.WaitOne(_refreshInterval);
                    if (token.IsCancellationRequested) break;
                    ctx.UpdateTarget(Build());
                    ctx.Refresh();
                }

                // Leave the picture behind: everything revealed so far, at rest.
                _settled = true;
                ctx.UpdateTarget(Build());
                ctx.Refresh();
            });
    }

    /// <summary>The full display at the current playback position, for tests.</summary>
    internal IRenderable Build()
    {
        var info = _info!;
        var canvas = _canvas!;
        TimeSpan elapsed;
        float[] left, right;
        float gain;
        lock (_gate)
        {
            elapsed = _elapsed;
            left = _left.AsSpan(0, _count).ToArray();
            right = _right.AsSpan(0, _count).ToArray();
            gain = _gain.Gain;
        }

        var frame = canvas.Frame(elapsed, _settled);
        var lines = new List<IRenderable>();
        var labelStyle = Style.Parse(Label);
        for (var row = 0; row < (canvas.Height + 1) / 2; row++)
        {
            var segments = new List<Segment> { new(_labels[row], labelStyle) };
            segments.AddRange(SpectrogramCanvas.RowSegments(frame, canvas.Width, canvas.Height, row));
            lines.Add(new SegmentLine(segments));
        }

        if (gain != 1f)
        {
            left = ScopeAutoGain.Apply(left, gain);
            right = ScopeAutoGain.Apply(right, gain);
        }

        var scope = OscilloscopeRenderer.Render(left, right, canvas.Width, ScopeRows);
        var pad = new string(' ', _labels.Length > 0 ? _labels[0].Length : 0);
        for (var r = 0; r < scope.Height; r++)
            lines.Add(new Markup(pad + LiveMidiPlaybackView.ScopeRow(scope, r)));

        var panel = new Panel(new Rows(lines))
        {
            Border = BoxBorder.Rounded,
            BorderStyle = Style.Parse(Frame),
            Padding = new Padding(0, 0),
            Expand = false,
        };

        var length = info.Audio.Duration;
        var fraction = length <= TimeSpan.Zero ? 1.0 : Math.Clamp(elapsed / length, 0.0, 1.0);
        var time = $"{MidiPlaybackTime.Format(elapsed)} / {MidiPlaybackTime.Format(length)}";
        var width = canvas.Width + pad.Length + 2;
        var barWidth = Math.Max(4, width - time.Length - 3);
        var bar = new Markup(" " + LiveMidiPlaybackView.ProgressBar(fraction, barWidth) + $"  [bold]{Markup.Escape(time)}[/]");
        var title = new Markup($" [grey]Spectrogram of[/] [bold]'{Markup.Escape(info.Path)}'[/] [grey]·[/] {Markup.Escape(info.Range.ToString())}");

        return new Rows(panel, bar, title);
    }
}
