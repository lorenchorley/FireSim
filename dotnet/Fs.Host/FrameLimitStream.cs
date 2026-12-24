// Between the socket and the framework's WebSocket: reads the frame headers, holds the size limit of a message (a too large one
// is refused from its header, before a byte of it is read), sees pongs and counts the bytes. Takes the place of `maxPayload`,
// `socket.bytesRead` and the 'pong' event of the `ws` package in desktop/server.ts. The framework does the protocol itself
// (masking, opcodes, fragmentation, UTF-8).
namespace Fs.Host;

internal sealed class FrameLimitStream(Stream inner, long limit) : Stream
{
    private readonly byte[] _header = new byte[14];
    private int _have;
    private int _need = 2;
    private long _payload;
    private long _message;
    private long _bytesRead;
    private volatile bool _discard;

    /// <summary>The largest message from now on.</summary>
    public long Limit { get; set; } = limit;
    /// <summary>A header asked for more than <see cref="Limit"/>: nothing more is handed on.</summary>
    public Action? TooBig { get; set; }
    public Action? Pong { get; set; }
    public long BytesRead => Interlocked.Read(ref _bytesRead);

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Length == 0) return await inner.ReadAsync(buffer, cancellationToken);
        if (_discard) return await Drain(cancellationToken);
        var want = _payload > 0 ? _payload : _need - _have;
        var n = await inner.ReadAsync(buffer[..(int)Math.Min(buffer.Length, want)], cancellationToken);
        if (n == 0) return 0;
        Interlocked.Add(ref _bytesRead, n);
        if (_payload > 0)
        {
            _payload -= n;
            return n;
        }
        buffer.Span[..n].CopyTo(_header.AsSpan(_have));
        _have += n;
        if (_have < _need) return n;
        if (Header()) return n;
        _discard = true;
        TooBig?.Invoke();
        return await Drain(cancellationToken);
    }

    /// <summary>Read and drop what the peer still sends, so that the close frame reaches it; returns at its end.</summary>
    public async ValueTask<int> Drain(CancellationToken cancellationToken)
    {
        var sink = new byte[16 * 1024];
        int n;
        while ((n = await inner.ReadAsync(sink, cancellationToken)) > 0) Interlocked.Add(ref _bytesRead, n);
        return 0;
    }

    // Called with the bytes of a header so far. False: the message is too large.
    private bool Header()
    {
        var length = _header[1] & 0x7F;
        var masked = (_header[1] & 0x80) != 0;
        var size = 2 + (length == 126 ? 2 : length == 127 ? 8 : 0) + (masked ? 4 : 0);
        if (size > _need)
        {
            _need = size;
            return true;
        }
        ulong payload = (ulong)length;
        if (length == 126) payload = (ulong)(_header[2] << 8 | _header[3]);
        else if (length == 127)
        {
            payload = 0;
            for (var i = 2; i < 10; i++) payload = payload << 8 | _header[i];
        }
        var opcode = _header[0] & 0x0F;
        var final = (_header[0] & 0x80) != 0;
        // A frame the framework refuses anyway (a reserved bit, not masked) is left to it: its close says 1002.
        var sound = masked && (_header[0] & 0x70) == 0;
        if (sound && opcode <= 2)
        {
            if (opcode != 0) _message = 0;
            if (payload > (ulong)Math.Max(0, Limit - _message)) return false;
            _message += (long)payload;
            if (final) _message = 0;
        }
        if (opcode == 10) Pong?.Invoke();
        _have = 0;
        _need = 2;
        _payload = payload > long.MaxValue ? long.MaxValue : (long)payload;
        return true;
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => inner.WriteAsync(buffer, cancellationToken);
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => inner.WriteAsync(buffer, offset, count, cancellationToken);
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
    public override void Flush() => inner.Flush();
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    // The connection owns the inner stream: the framework disposing this one must not stop the drain after a refusal.
}
