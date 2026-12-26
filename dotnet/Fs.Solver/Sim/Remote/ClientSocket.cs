// The WebSocket of the platform behind ISocketLike (the browser's WebSocket in the TypeScript): events come one at a
// time, in order, and sends leave in the order they were made.
using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

namespace Fs.Solver.Sim.Remote;

internal sealed class ClientSocket : ISocketLike
{
    readonly ClientWebSocket _ws = new();
    readonly Uri _url;
    readonly CancellationTokenSource _stop = new();
    readonly Channel<Func<Task>> _out = Channel.CreateUnbounded<Func<Task>>(new UnboundedChannelOptions { SingleReader = true });
    volatile int _state; // 0 connecting, 1 open, 2 closing, 3 closed

    public ClientSocket(string url)
    {
        _url = new Uri(url);
        if (RemoteSimController.Origin is { } origin) _ws.Options.SetRequestHeader("Origin", origin);
    }

    public int ReadyState => _state;
    public Action? OnOpen { get; set; }
    public Action<object>? OnMessage { get; set; }
    public Action<int, string?>? OnClose { get; set; }
    public Action? OnError { get; set; }

    /// <summary>Connect, once the callbacks are set.</summary>
    public void Start() => _ = Task.Run(RunAsync);

    public void Send(string data) => Queue(() => _ws.SendAsync(Encoding.UTF8.GetBytes(data), WebSocketMessageType.Text, true, _stop.Token));

    public void Send(byte[] data) => Queue(() => _ws.SendAsync(data, WebSocketMessageType.Binary, true, _stop.Token));

    void Queue(Func<Task> send)
    {
        if (_state == 1) _out.Writer.TryWrite(send);
    }

    public void Close(int? code = null, string? reason = null)
    {
        if (_state >= 2) return;
        bool open = _state == 1;
        _state = 2;
        if (!open)
        {
            _stop.Cancel();
            return;
        }
        _out.Writer.TryWrite(async () =>
        {
            await _ws.CloseOutputAsync((WebSocketCloseStatus)(code ?? 1000), reason, _stop.Token).ConfigureAwait(false);
            // A host that does not answer the close must not keep the socket.
            _stop.CancelAfter(TimeSpan.FromSeconds(5));
        });
        _out.Writer.TryComplete();
    }

    async Task RunAsync()
    {
        int code = 1006;
        string? reason = null;
        try
        {
            await _ws.ConnectAsync(_url, _stop.Token).ConfigureAwait(false);
            _state = 1;
            Task writer = Task.Run(WriteAsync);
            OnOpen?.Invoke();
            var buffer = new byte[64 * 1024];
            var message = new MemoryStream();
            while (true)
            {
                ValueWebSocketReceiveResult got = await _ws.ReceiveAsync(buffer.AsMemory(), _stop.Token).ConfigureAwait(false);
                if (got.MessageType == WebSocketMessageType.Close)
                {
                    code = _ws.CloseStatus is { } status ? (int)status : 1005;
                    reason = _ws.CloseStatusDescription;
                    if (_ws.State == WebSocketState.CloseReceived)
                        await _ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, _stop.Token).ConfigureAwait(false);
                    break;
                }
                message.Write(buffer, 0, got.Count);
                if (!got.EndOfMessage) continue;
                byte[] whole = message.ToArray();
                message.SetLength(0);
                OnMessage?.Invoke(got.MessageType == WebSocketMessageType.Text ? Encoding.UTF8.GetString(whole) : whole);
            }
        }
        catch (Exception)
        {
            if (_state < 2) OnError?.Invoke();
        }
        _state = 3;
        _out.Writer.TryComplete();
        OnClose?.Invoke(code, reason);
        _ws.Dispose();
    }

    async Task WriteAsync()
    {
        try
        {
            await foreach (Func<Task> send in _out.Reader.ReadAllAsync().ConfigureAwait(false)) await send().ConfigureAwait(false);
        }
        catch (Exception)
        {
            _ws.Abort(); // the read side reports the end of the link
        }
    }
}
