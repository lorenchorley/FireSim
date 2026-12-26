// The run on screen as an IStoredRun, for the replay and the comparison of the air views. New in .NET (no TypeScript).
using Fs.App.Analysis;

namespace Fs.App.Screens.Sim;

/// <summary>The pictures the history store holds at this moment. It holds no copy, so the store's size limit is its own.</summary>
public sealed class SnapshotRun(string name, SnapshotStore store, IFrameEncoder encoder) : IStoredRun
{
    private readonly double[] _times = store.Times();

    public string Name { get; } = name;
    public IReadOnlyList<double> Times => _times;

    public ValueTask<byte[]> Frame(int index) =>
        ValueTask.FromResult(encoder.Encode(store.Detached(_times[index]) ?? throw new InvalidOperationException("The history holds no picture.")));
}

/// <summary>
/// A copy of part of a run, kept to compare with what is calculated later: the last picture and pictures spread evenly
/// before it, as many as the byte budget holds (at most <see cref="MostPictures"/>). The air of a comparison is that of the
/// kept picture at or before the compared time.
/// </summary>
public sealed class KeptRun : IStoredRun
{
    public const int MostPictures = 24;

    private readonly List<double> _times;
    private readonly List<byte[]> _frames;

    private KeptRun(string name, List<double> times, List<byte[]> frames) => (Name, _times, _frames) = (name, times, frames);

    public string Name { get; }
    public IReadOnlyList<double> Times => _times;
    public double Bytes => _frames.Sum(f => (double)f.Length);
    public ValueTask<byte[]> Frame(int index) => ValueTask.FromResult(_frames[index]);

    public static async Task<KeptRun> Of(string name, IStoredRun run, double maxBytes)
    {
        var count = run.Times.Count;
        if (count == 0) throw new ArgumentException("The run holds no picture.", nameof(run));
        var last = await run.Frame(count - 1);
        var room = (int)Math.Clamp(Math.Floor(maxBytes / Math.Max(1, last.Length)), 1, Math.Min(MostPictures, count));
        var times = new List<double>();
        var frames = new List<byte[]>();
        for (var k = 0; k < room - 1; k++)
        {
            var i = (int)Math.Floor((double)k * (count - 1) / (room - 1));
            times.Add(run.Times[i]);
            frames.Add(await run.Frame(i));
        }

        times.Add(run.Times[count - 1]);
        frames.Add(last);
        return new KeptRun(name, times, frames);
    }
}
