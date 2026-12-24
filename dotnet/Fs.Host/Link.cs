// One WebSocket connection: an ordered send queue, one reader, and the ways a connection ends. Takes the place of the `ws`
// socket object in desktop/server.ts (send, bufferedAmount, close, terminate, pause).
using System.Net.WebSockets;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http;

namespace Fs.Host;

internal enum ReadKind
{
    Message,
    /// <summary>The peer's close frame.</summary>
    Close,
    /// <summary>The connection is gone without one.</summary>
    Gone,
    /// <summary>The peer broke the protocol or the size limit.</summary>
    Broken,
}

internal readonly record struct Read(ReadKind Kind, byte[] Data, bool Text = false, int Code = 1006);

internal sealed class Link
{
    private const int ChunkBytes = 64 * 1024;

    private readonly record struct Outgoing(byte[]? Data, bool Text, int Code, string? Reason);

    private readonly HttpContext _context;
    private readonly WebSocket _socket;
    private readonly Channel<Outgoing> _outbox = Channel.CreateUnbounded<Outgoing>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _dead = new();
    private readonly object _sync = new();
    private readonly byte[] _chunk = new byte[ChunkBytes];
    private readonly Task _writer;
    private long _buffered;
    private bool _closing;
    private bool _done;

    public Link(HttpContext context, WebSocket socket, FrameLimitStream stream, string address)
    {
        _context = context;
        _socket = socket;
        Stream = stream;
        Address = address;
        Dead = _dead.Token;
        _writer = Write();
    }

    public FrameLimitStream Stream { get; }
    public string Address { get; }
    /// <summary>Cancelled when the connection is dropped.</summary>
    public CancellationToken Dead { get; }
    public long Buffered => Interlocked.Read(ref _buffered);
    /// <summary>After each frame that left the queue.</summary>
    public Action? Sent { get; set; }

    public bool Open
    {
        get
        {
            lock (_sync) return !_closing && !_done && !Dead.IsCancellationRequested;
        }
    }

    public void Send(byte[] data, bool text = false)
    {
        lock (_sync)
        {
            if (_closing || _done) return;
            Interlocked.Add(ref _buffered, data.Length);
            _outbox.Writer.TryWrite(new Outgoing(data, text, 0, null));
        }
    }

    /// <summary>Queue the close frame, after what waits. Once: a second call does nothing. 1005 sends a close without a code.</summary>
    public void Close(int code, string? reason = null)
    {
        lock (_sync)
        {
            if (_closing || _done) return;
            _closing = true;
            _outbox.Writer.TryWrite(new Outgoing(null, false, code, reason));
            _outbox.Writer.TryComplete();
        }
    }

    /// <summary>Drop the connection after <paramref name="ms"/> if the peer has not finished the closing handshake by then.</summary>
    public void KillAfter(int ms)
    {
        lock (_sync)
            if (!_done) _dead.CancelAfter(ms);
    }

    public void Terminate()
    {
        lock (_sync)
            if (!_done) _dead.Cancel();
    }

    private async Task Write()
    {
        try
        {
            await foreach (var m in _outbox.Reader.ReadAllAsync(Dead))
            {
                if (m.Data is null)
                {
                    await _socket.CloseOutputAsync((WebSocketCloseStatus)m.Code, m.Code == 1005 ? null : m.Reason, Dead);
                    return;
                }
                await _socket.SendAsync(m.Data.AsMemory(), m.Text ? WebSocketMessageType.Text : WebSocketMessageType.Binary, true, Dead);
                Interlocked.Add(ref _buffered, -m.Data.Length);
                Sent?.Invoke();
            }
        }
        catch (Exception e) when (e is WebSocketException or IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            // The connection is finished: the reader says how.
        }
    }

    /// <summary>The next whole message, or how the connection ended.</summary>
    public async Task<Read> Receive()
    {
        List<byte[]>? parts = null;
        var total = 0;
        try
        {
            while (true)
            {
                var r = await _socket.ReceiveAsync(_chunk.AsMemory(), Dead);
                if (r.MessageType == WebSocketMessageType.Close) return new Read(ReadKind.Close, [], false, (int?)_socket.CloseStatus ?? 1005);
                var part = _chunk.AsSpan(0, r.Count).ToArray();
                total += r.Count;
                if (r.EndOfMessage)
                {
                    var data = part;
                    if (parts is not null)
                    {
                        data = new byte[total];
                        var at = 0;
                        foreach (var p in parts.Append(part))
                        {
                            p.CopyTo(data, at);
                            at += p.Length;
                        }
                    }
                    return new Read(ReadKind.Message, data, r.MessageType == WebSocketMessageType.Text);
                }
                (parts ??= []).Add(part);
            }
        }
        catch (WebSocketException e) when (e.WebSocketErrorCode != WebSocketError.ConnectionClosedPrematurely && !Dead.IsCancellationRequested && e.InnerException is not IOException)
        {
            return new Read(ReadKind.Broken, []);
        }
        catch (Exception e) when (e is WebSocketException or IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            return new Read(ReadKind.Gone, []);
        }
    }

    /// <summary>Read and drop messages until the connection ends.</summary>
    public async Task ReceiveToEnd()
    {
        Read r;
        do r = await Receive();
        while (r.Kind == ReadKind.Message);
        if (r.Kind == ReadKind.Close) Close(r.Code);
    }

    /// <summary>The last thing done with a connection: let the queued frames go, then end it.</summary>
    public async Task Finish()
    {
        lock (_sync) _outbox.Writer.TryComplete();
        KillAfter(1000);
        await _writer;
        // After a refusal the peer may still be sending: what is unread when the socket closes would reset it, and the close frame
        // would be lost.
        if (!Dead.IsCancellationRequested && _socket.State is not WebSocketState.Closed)
        {
            try
            {
                await Stream.Drain(Dead);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
            {
            }
        }
        var dropped = Dead.IsCancellationRequested;
        lock (_sync) _done = true;
        _socket.Dispose();
        _dead.Dispose();
        if (dropped) _context.Abort();
    }
}
