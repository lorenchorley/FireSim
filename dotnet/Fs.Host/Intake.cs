// What a client can make the simulation keep for one scenario, counted in bytes. Port of desktop/intake.ts.
namespace Fs.Host;

public sealed class Intake(long max = Intake.MaxKeptBytes)
{
    public const long MaxKeptBytes = 32 * 1024 * 1024;

    private static readonly HashSet<string> Recorded = new(StringComparer.Ordinal) { "ignite", "edit", "removeEdit", "removeIgnition", "setOption", "setQuality" };
    private static readonly HashSet<string> Immediate = new(StringComparer.Ordinal) { "init", "run", "pause" };

    private long _kept;

    public void Reset() => _kept = 0;

    /// <summary>Count a message; false when it would be kept and there is no room left. <paramref name="ready"/>: the simulation has spun up.</summary>
    public bool Take(string type, long bytes, bool ready)
    {
        if (Immediate.Contains(type) || (ready && !Recorded.Contains(type))) return true;
        if (_kept + bytes + WorkerEngines.FrameOverheadBytes > max) return false;
        _kept += bytes + WorkerEngines.FrameOverheadBytes;
        return true;
    }
}
