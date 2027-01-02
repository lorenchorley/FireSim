// The C# side of the photo marks on the walls of the map (bridge/cliff/cliffLayer.ts).
using Microsoft.JSInterop;

namespace Fs.Map;

/// <summary>
/// The marks of a photo and its camera. Camera: x, y, height, then the right, down and forward directions. Marks: four bytes a
/// pixel (dark, light, plants, water). Depth: float32 distance of the 10 m ground, 0 for sky. Relief: one byte a pixel, metres
/// out (over 128) or in (under 128) in steps of 0.05.
/// </summary>
public sealed record CliffPaint(double[] Camera, double FocalPx, int Width, int Height, byte[] Marks, byte[] Depth, int DepthWidth, int DepthHeight, byte[] Relief);

public sealed record CliffState(bool Shown, bool BySight);

public sealed class CliffView : IAsyncDisposable
{
    private readonly IJSObjectReference _cliff;

    private CliffView(IJSObjectReference cliff) => _cliff = cliff;

    internal static async Task<CliffView> Create(IJSObjectReference map) => new(await map.InvokeAsync<IJSObjectReference>("cliffView"));

    /// <summary><paramref name="words"/>: the lines of the mark on the map, shown as long as the marks are drawn.</summary>
    public ValueTask<CliffState> Set(CliffPaint paint, string[] words) => _cliff.InvokeAsync<CliffState>("set", paint, words);
    public ValueTask Remove() => _cliff.InvokeVoidAsync("remove");
    public ValueTask<CliffState?> State() => _cliff.InvokeAsync<CliffState?>("state");
    public ValueTask Shown(bool on) => _cliff.InvokeVoidAsync("shown", on);
    /// <summary>Colours the parts of the walls that the photo sees.</summary>
    public ValueTask BySight(bool on) => _cliff.InvokeVoidAsync("bySight", on);
    /// <summary>x, y, height, kind for each place: 0 the camera, 1 what it looks at, 2 a matched point.</summary>
    public ValueTask Marks(double[] places) => _cliff.InvokeVoidAsync("marks", places);

    /// <summary>The map ends its own part when it is disposed; this lets go of the reference.</summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _cliff.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
            // The page is gone.
        }
    }
}
