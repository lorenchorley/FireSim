// When the application and the desktop host ask .NET to collect. A picture of a fine grid is 15 MiB of arrays and 15 MiB more once it is
// encoded, all in the large object heap. .NET collects that heap only when it has grown by about as much as it holds, so a host that held
// 540 MiB went to 1,100, and the application that held 700 went to 3,000 after three simulations. V8 counts these bytes and collects
// sooner. Nothing here changes a result.
namespace Fs.Solver.Sim;

public sealed class PictureMemory
{
    /// <summary>Allocated since the last request before the next one: about two pictures of a 10 m grid over 6 km.</summary>
    public const long EveryBytes = 64L * 1024 * 1024;

    /// <summary>One heap for all sessions, so one count.</summary>
    public static readonly PictureMemory Shared = new(() => GC.GetTotalAllocatedBytes(), () => GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false),
        () => GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true));

    private readonly Func<long> _allocated;
    private readonly Action _collect;
    private readonly Action _giveBack;
    private long _last;
    private int _sessions;

    /// <param name="collect">Collect beside the running simulations.</param>
    /// <param name="giveBack">Collect and give the free memory back to the system. Everything waits for it.</param>
    public PictureMemory(Func<long> allocated, Action collect, Action giveBack)
    {
        _allocated = allocated;
        _collect = collect;
        _giveBack = giveBack;
        _last = allocated();
    }

    /// <summary>A picture was made or encoded: collect in the background when enough was allocated since the last time.</summary>
    public void PictureMade()
    {
        var last = Volatile.Read(ref _last);
        var now = _allocated();
        if (now - last >= EveryBytes && Interlocked.CompareExchange(ref _last, now, last) == last) _collect();
    }

    public void SessionStarted() => Interlocked.Increment(ref _sessions);

    /// <summary>
    /// A session ended: what it held goes now, because an idle program allocates nothing and would never collect. After the last
    /// one the memory goes back to the system too; before that the pause would be felt in the other simulations.
    /// </summary>
    public void SessionEnded()
    {
        Volatile.Write(ref _last, _allocated());
        if (Interlocked.Decrement(ref _sessions) == 0) _giveBack();
        else _collect();
    }
}
