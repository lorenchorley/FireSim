// When the host asks .NET to collect. A picture of a fine grid is 15 MiB of arrays and is sent as a frame of 15 MiB more, all in
// the large object heap. .NET collects that heap only when it has grown by about as much as it holds, so a session that holds
// 540 MiB went to 1,100 MiB. V8 counts these bytes and collects sooner. Nothing here changes a result.
namespace Fs.Host;

internal sealed class PictureMemory
{
    /// <summary>Allocated since the last request before the next one: about two pictures of a 10 m grid over 6 km.</summary>
    public const long EveryBytes = 64 * MemoryBound.Mib;

    /// <summary>One heap for all sessions, so one count.</summary>
    public static readonly PictureMemory Shared = new(() => GC.GetTotalAllocatedBytes(), () => GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false));

    private readonly Func<long> _allocated;
    private readonly Action _collect;
    private long _last;

    public PictureMemory(Func<long> allocated, Action collect)
    {
        _allocated = allocated;
        _collect = collect;
        _last = allocated();
    }

    /// <summary>A frame was handed to the connection: collect in the background when enough was allocated since the last time.</summary>
    public void FramePosted()
    {
        var last = Volatile.Read(ref _last);
        var now = _allocated();
        if (now - last >= EveryBytes && Interlocked.CompareExchange(ref _last, now, last) == last) _collect();
    }

    /// <summary>A session ended: what it held goes now, because an idle host allocates nothing and would never collect.</summary>
    public void SessionEnded()
    {
        Volatile.Write(ref _last, _allocated());
        _collect();
    }
}
