using Pixelbadger.Toolkit.CommandLine;
using Pixelbadger.Toolkit.Components;
using Spectre.Console;

namespace Pixelbadger.Toolkit.Services.Audio.Spectral;

/// <summary>Chooses between the live terminal view and the plain-line view, on the same rule as MIDI playback.</summary>
public static class SpectrogramViewFactory
{
    public static ISpectrogramPlaybackView Create(TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        return MidiPlaybackViewFactory.ShouldUseLiveView(ToolkitConsole.IsCaptured, Console.IsOutputRedirected, AnsiConsole.Profile.Capabilities.Interactive)
            ? new LiveSpectrogramView(AnsiConsole.Console)
            : new PlainSpectrogramView(output);
    }
}
