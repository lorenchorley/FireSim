// A simulated link between a client and the host, for the slow-link measurement: a TCP proxy that holds each direction to a
// rate and adds a delay. A model of a link on one machine: no loss, no jitter, fixed queue. Port of desktop/throttle.ts.
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;

namespace Fs.Host;

/// <summary><see cref="BitsPerSecond"/> and <see cref="OneWayDelayMs"/> are for each way.</summary>
public sealed record LinkShape(double BitsPerSecond, double OneWayDelayMs, long QueueBytes = 256 * 1024);

public sealed class DirectionStats
{
    private long _bytes;
    private long _peak;

    /// <summary>Bytes delivered.</summary>
    public long Bytes => Interlocked.Read(ref _bytes);
    /// <summary>The most bytes that were on the way at once.</summary>
    public long PeakQueuedBytes => Interlocked.Read(ref _peak);

    internal void Delivered(long n) => Interlocked.Add(ref _bytes, n);

    internal void Queued(long n)
    {
        long seen;
        while ((seen = Interlocked.Read(ref _peak)) < n && Interlocked.CompareExchange(ref _peak, n, seen) != seen)
        {
        }
    }
}

public sealed class ThrottledLink : IAsyncDisposable
{
    /// <summary>A chunk is cut into segments of this size before it is timed.</summary>
    private const int SegmentBytes = 16 * 1024;

    private readonly Socket _listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _sync = new();
    private readonly HashSet<Socket> _live = [];
    private readonly IPEndPoint _target;
    private readonly LinkShape _shape;
    private readonly Func<double> _now;

    /// <summary>The port on 127.0.0.1 to connect the client to.</summary>
    public int Port { get; }
    /// <summary>Client to host, summed over every connection.</summary>
    public DirectionStats Up { get; } = new();
    /// <summary>Host to client.</summary>
    public DirectionStats Down { get; } = new();

    private ThrottledLink(IPEndPoint target, LinkShape shape, Func<double> now)
    {
        _target = target;
        _shape = shape;
        _now = now;
        _listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        _listener.Listen(16);
        Port = ((IPEndPoint)_listener.LocalEndPoint!).Port;
        _ = Accept();
    }

    public static ThrottledLink Start(IPEndPoint target, LinkShape shape, Func<double>? now = null)
    {
        if (!(shape.BitsPerSecond > 0) || !(shape.OneWayDelayMs >= 0)) throw new ArgumentException("A link needs a rate above 0 and a delay of 0 or more.");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        return new ThrottledLink(target, shape, now ?? (() => clock.Elapsed.TotalMilliseconds));
    }

    private async Task Accept()
    {
        try
        {
            while (!_stop.IsCancellationRequested) _ = Connect(await _listener.AcceptAsync(_stop.Token));
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }
    }

    private async Task Connect(Socket client)
    {
        var host = new Socket(_target.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        lock (_sync)
        {
            _live.Add(client);
            _live.Add(host);
        }
        using var broken = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        try
        {
            await host.ConnectAsync(_target, broken.Token);
            // A side that has finished sending still has bytes on the way: one direction ending does not close the other.
            await Task.WhenAll(Pump(client, host, Up, broken), Pump(host, client, Down, broken));
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }
        finally
        {
            lock (_sync)
            {
                _live.Remove(client);
                _live.Remove(host);
            }
            client.Dispose();
            host.Dispose();
        }
    }

    private async Task Pump(Socket from, Socket to, DirectionStats stats, CancellationTokenSource broken)
    {
        var onTheWay = Channel.CreateUnbounded<(byte[] Data, double At)>();
        long queued = 0;
        using var room = new SemaphoreSlim(0);
        var waiting = 0;

        async Task Read()
        {
            var chunk = new byte[64 * 1024];
            var freeAt = 0.0; // when the link has sent what it has taken so far
            int n;
            while ((n = await from.ReceiveAsync(chunk.AsMemory(), broken.Token)) > 0)
            {
                var t = _now();
                for (var o = 0; o < n; o += SegmentBytes)
                {
                    var data = chunk.AsSpan(o, Math.Min(SegmentBytes, n - o)).ToArray();
                    freeAt = Math.Max(freeAt, t) + data.Length * 8000.0 / _shape.BitsPerSecond;
                    stats.Queued(Interlocked.Add(ref queued, data.Length));
                    onTheWay.Writer.TryWrite((data, freeAt + _shape.OneWayDelayMs));
                }
                // Too much on the way: stop reading, as a full receive window would, until half of it has arrived.
                while (Interlocked.Read(ref queued) > _shape.QueueBytes)
                {
                    Volatile.Write(ref waiting, 1);
                    await room.WaitAsync(broken.Token);
                }
            }
            onTheWay.Writer.TryComplete();
        }

        async Task Write()
        {
            await foreach (var (data, at) in onTheWay.Reader.ReadAllAsync(broken.Token))
            {
                var wait = at - _now();
                if (wait > 0) await Task.Delay(TimeSpan.FromMilliseconds(wait), broken.Token);
                for (var sent = 0; sent < data.Length;) sent += await to.SendAsync(data.AsMemory(sent), broken.Token);
                stats.Delivered(data.Length);
                if (Interlocked.Add(ref queued, -data.Length) <= _shape.QueueBytes / 2 && Interlocked.Exchange(ref waiting, 0) == 1) room.Release();
            }
            to.Shutdown(SocketShutdown.Send);
        }

        async Task Guarded(Func<Task> run)
        {
            try
            {
                await run();
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                broken.Cancel();
            }
        }

        await Task.WhenAll(Guarded(Read), Guarded(Write));
    }

    public ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _listener.Dispose();
        lock (_sync)
            foreach (var s in _live) s.Dispose();
        return ValueTask.CompletedTask;
    }
}
