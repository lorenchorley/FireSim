// The host run inside another program, the paths of static files and the simulated slow link. From desktop/throttle.test.ts
// and staticFiles.test.ts; the protocol is tested by dotnet/conformance.
using System.Net;
using System.Net.Sockets;
using Fs.Host;

namespace Fs.Host.Tests;

[TestClass]
public sealed class HostTests
{
    private static HostOptions Options(int port) => new()
    {
        DistDir = ".",
        Port = port,
        Code = "ABCD2345",
        Name = "test",
        Engines = WorkerEngines.Create(_ => new NotPortedEngineCore()),
        Log = _ => { },
    };

    /// <summary>
    /// What:  a host that is stopped and started again on the same port, in one process.
    /// Why:   the Windows program could not stop its host or start it again.
    /// ELI18: A program can stop the host. The port is then free.
    /// </summary>
    [TestMethod]
    [TestCategory("HostEngine")]
    public async Task CloseAsync_InProcess_FreesThePort()
    {
        // Arrange
        var first = await HostServer.StartAsync(Options(0));
        var port = first.Port;
        // Act
        await first.CloseAsync();
        await using var second = await HostServer.StartAsync(Options(port));
        // Assert
        Assert.AreEqual(port, second.Port);
    }

    /// <summary>
    /// What:  URL paths as the standard normalises them.
    /// Why:   a dot segment could reach a file outside the app, or a page would not be found.
    /// ELI18: The host reads the path as a browser does.
    /// </summary>
    [TestMethod]
    [TestCategory("HostStatic")]
    [DataRow("/a/../b", "/b")]
    [DataRow("/a/%2E%2e/b?x=/../", "/b")]
    [DataRow("/../../secret", "/secret")]
    [DataRow("/a\\..\\b", "/b")]
    [DataRow("/a/.", "/a/")]
    [DataRow("//host/x", "/x")]
    [DataRow("http://host/x", "/x")]
    [DataRow("/..%2fx", "/..%2fx")]
    [DataRow("*", null)]
    public void Pathname_Target_IsNormalised(string target, string? expected)
    {
        // Arrange and Act
        var path = StaticFiles.Pathname(target);
        // Assert
        Assert.AreEqual(expected, path);
    }

    /// <summary>
    /// What:  paths that try to leave the folder, or name a dot file.
    /// Why:   any file of the computer would go to the network.
    /// ELI18: The host gives only the files of the app.
    /// </summary>
    [TestMethod]
    [TestCategory("HostStatic")]
    [DataRow("/..%2fsecret.txt", 400)]
    [DataRow("/a%5cb", 400)]
    [DataRow("/a%00b", 400)]
    [DataRow("/%zz", 400)]
    [DataRow("/%c0%af", 400)]
    [DataRow("x", 400)]
    [DataRow("/.env", 404)]
    [DataRow("/%2eenv", 404)]
    [DataRow("/nope", 404)]
    public void Resolve_HostilePath_IsRefused(string path, int status)
    {
        // Arrange
        var root = AppContext.BaseDirectory;
        // Act
        var resolved = StaticFiles.Resolve(root, path);
        // Assert
        Assert.AreEqual(status, resolved.Status);
    }

    private static (Socket Server, IPEndPoint Address) Listen()
    {
        var server = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        server.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        server.Listen(1);
        return (server, (IPEndPoint)server.LocalEndPoint!);
    }

    private static async Task<int> ReceiveAll(Socket from, byte[] into)
    {
        var at = 0;
        int n;
        while (at < into.Length && (n = await from.ReceiveAsync(into.AsMemory(at))) > 0) at += n;
        return at;
    }

    /// <summary>
    /// What:  400 kB through a link of 16 Mbit/s with 60 ms of delay.
    /// Why:   the measures of a slow network would be false, or bytes would be lost.
    /// ELI18: The link is slow. All the bytes arrive in order.
    /// </summary>
    [TestMethod]
    [TestCategory("HostLink")]
    public async Task ThrottledLink_Transfer_TakesTheTimeOfTheRateAndKeepsTheBytes()
    {
        // Arrange
        var (server, address) = Listen();
        using var listening = server;
        await using var link = ThrottledLink.Start(address, new LinkShape(16_000_000, 60));
        using var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await client.ConnectAsync(new IPEndPoint(IPAddress.Loopback, link.Port));
        using var far = await server.AcceptAsync();
        var sent = Enumerable.Range(0, 400_000).Select(i => (byte)(i * 31 + (i >> 8))).ToArray();
        var received = new byte[sent.Length];
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // Act
        var send = client.SendAsync(sent);
        var count = await ReceiveAll(far, received).WaitAsync(TimeSpan.FromSeconds(20));
        var took = clock.ElapsedMilliseconds;
        await send;
        // Assert
        Assert.AreEqual(sent.Length, count);
        CollectionAssert.AreEqual(sent, received);
        Assert.IsTrue(took is > 240 and < 3000, $"{took} ms");
        Assert.AreEqual(sent.Length, link.Up.Bytes);
    }

    /// <summary>
    /// What:  16 MiB written at once through a link of 1 MB/s.
    /// Why:   the link would take the whole send, and the measures of a slow network would be false.
    /// ELI18: A slow link makes the sender wait.
    /// </summary>
    [TestMethod]
    [TestCategory("HostLink")]
    public async Task ThrottledLink_FastSender_HoldsOnlyItsQueue()
    {
        // Arrange
        var (server, address) = Listen();
        using var listening = server;
        await using var link = ThrottledLink.Start(address, new LinkShape(8_000_000, 5, 128 * 1024));
        using var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await client.ConnectAsync(new IPEndPoint(IPAddress.Loopback, link.Port));
        using var far = await server.AcceptAsync();
        _ = client.SendAsync(new byte[16 * 1024 * 1024]);
        // Act
        await ReceiveAll(far, new byte[500_000]).WaitAsync(TimeSpan.FromSeconds(20));
        // Assert
        Assert.IsTrue(link.Up.PeakQueuedBytes <= (128 + 64 + 16) * 1024, $"{link.Up.PeakQueuedBytes}");
    }

    /// <summary>
    /// What:  a link with no rate or a negative delay.
    /// Why:   a measure with such a link would never end.
    /// ELI18: The link needs a speed.
    /// </summary>
    [TestMethod]
    [TestCategory("HostLink")]
    [DataRow(0, 0)]
    [DataRow(1_000_000, -1)]
    public void Start_NoRateOrNegativeDelay_Throws(double bits, double delay)
    {
        // Arrange
        var target = new IPEndPoint(IPAddress.Loopback, 1);
        // Act and Assert
        Assert.ThrowsExactly<ArgumentException>(() => ThrottledLink.Start(target, new LinkShape(bits, delay)));
    }
}
