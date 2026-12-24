// A finished or recorded run, for the playback and the comparison: pictures by time, each as one frame of the codec. New in .NET.
using Fs.Solver.Sim.Remote;

namespace Fs.App.Analysis;

public interface IStoredRun
{
    string Name { get; }
    /// <summary>Simulated times of the pictures (s), rising.</summary>
    IReadOnlyList<double> Times { get; }
    /// <summary>The picture as a codec frame: a snapshot, or a message that holds one.</summary>
    ValueTask<byte[]> Frame(int index);
}

public static class StoredRuns
{
    public static async Task<SimSnapshot> Snapshot(this IStoredRun run, int index) => Read(await run.Frame(index));

    public static SimSnapshot Read(byte[] frame)
    {
        var tree = Codec.DecodeValue(frame);
        return tree is OrderedDictionary<string, object?> o && o.TryGetValue("snapshot", out var inner) ? Codec.Bind<SimSnapshot>(inner) : Codec.Bind<SimSnapshot>(tree);
    }

    /// <summary>The run for <see cref="RunComparison"/>: its fire at the end, and its air at the time that will be compared.</summary>
    public static async Task<ComparedRun> ForComparison(this IStoredRun run, double comparedAt)
    {
        var last = await run.Snapshot(run.Times.Count - 1);
        var then = await run.Snapshot(PlaybackPlan.At(run.Times, comparedAt));
        return new ComparedRun(run.Name, last.Fire, last.Time, then.Atmosphere);
    }
}

/// <summary>A run kept in memory while it is calculated.</summary>
public sealed class MemoryRun(string name, IFrameEncoder encoder) : IStoredRun
{
    private readonly Lock _gate = new();
    private readonly List<double> _times = [];
    private readonly List<byte[]> _frames = [];

    public string Name { get; } = name;

    public IReadOnlyList<double> Times
    {
        get { lock (_gate) return [.. _times]; }
    }

    public ValueTask<byte[]> Frame(int index)
    {
        lock (_gate) return ValueTask.FromResult(_frames[index]);
    }

    /// <summary>Adds a picture; pictures at or after its time are dropped first (the run went back and was calculated again).</summary>
    public void Add(SimSnapshot snapshot)
    {
        var frame = encoder.Encode(snapshot);
        lock (_gate)
        {
            var keep = _times.FindIndex(t => t >= snapshot.Time);
            if (keep >= 0)
            {
                _times.RemoveRange(keep, _times.Count - keep);
                _frames.RemoveRange(keep, _frames.Count - keep);
            }

            _times.Add(snapshot.Time);
            _frames.Add(frame);
        }
    }
}

/// <summary>A run recorded in a folder: init.bin and snap-SECONDS.bin, as dotnet/ts-export writes them.</summary>
public sealed class FolderRun : IStoredRun
{
    private readonly string _folder;
    private readonly List<(double Time, string File)> _files;

    public FolderRun(string folder)
    {
        _folder = folder;
        Name = Path.GetFileName(folder.TrimEnd('/', '\\'));
        _files = Directory.EnumerateFiles(folder, "snap-*.bin")
            .Select(f => (Time: double.Parse(Path.GetFileNameWithoutExtension(f)[5..], System.Globalization.CultureInfo.InvariantCulture), File: f))
            .OrderBy(f => f.Time).ToList();
        Times = [.. _files.Select(f => f.Time)];
    }

    public string Name { get; }
    public IReadOnlyList<double> Times { get; }
    public async ValueTask<byte[]> Frame(int index) => await File.ReadAllBytesAsync(_files[index].File);

    public async Task<ScenarioData> Scenario() =>
        ((ToWorker.Init)Codec.DecodeMessage(await File.ReadAllBytesAsync(Path.Combine(_folder, "init.bin")))).Scenario;
}
