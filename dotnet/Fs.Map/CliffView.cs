// The C# side of the cliff surface on the map (bridge/cliff/cliffLayer.ts).
using Microsoft.JSInterop;

namespace Fs.Map;

/// <summary>The 10 m grid that the surface belongs to.</summary>
public sealed record CliffGridInfo(int Nx, int Ny, double CellSize, double X0, double Y0);

/// <summary>
/// One surface as bytes: cells and triangles are uint32, positions float32 (x east, y north, height), base the 10 m height under
/// each point (float32). Send only what the loader of the file has accepted.
/// </summary>
public sealed record CliffArrays(CliffGridInfo Grid, byte[] Cells, byte[] Positions, byte[] Sure, byte[] Kind, byte[] Rim, byte[] Triangles, byte[] Base);

public sealed record CliffState(bool Shown, bool ByConfidence, int Triangles, int SkirtTriangles);

public sealed class CliffView : IAsyncDisposable
{
    private readonly IJSObjectReference _cliff;

    private CliffView(IJSObjectReference cliff) => _cliff = cliff;

    internal static async Task<CliffView> Create(IJSObjectReference map) => new(await map.InvokeAsync<IJSObjectReference>("cliffView"));

    /// <summary><paramref name="words"/>: the lines of the mark on the map, shown as long as the surface is drawn.</summary>
    public ValueTask<CliffState> Set(CliffArrays arrays, string[] words) => _cliff.InvokeAsync<CliffState>("set", arrays, words);
    public ValueTask Remove() => _cliff.InvokeVoidAsync("remove");
    public ValueTask<CliffState?> State() => _cliff.InvokeAsync<CliffState?>("state");
    public ValueTask Shown(bool on) => _cliff.InvokeVoidAsync("shown", on);
    public ValueTask ByConfidence(bool on) => _cliff.InvokeVoidAsync("byConfidence", on);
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
