// Stand-ins the data tests share: a transport that answers from memory, the repository folder, PNG files.
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Fs.Scenario.Data;

namespace Fs.Scenario.Tests.DataLoading;

internal sealed record Call(string Url, string Method, string? Body, Dictionary<string, string> Headers);

/// <summary>Answers each request from a function and keeps what was asked. No socket is opened.</summary>
internal sealed class FakeHandler(Func<Call, int, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
{
    private readonly List<Call> calls = [];

    public List<Call> Calls
    {
        get { lock (calls) return [.. calls]; }
    }

    /// <summary>The steps in order; the last one repeats. A step is a response factory or an exception to throw.</summary>
    public static FakeHandler Script(params object[] steps) => new((_, n, _) =>
    {
        var step = steps[Math.Min(n, steps.Length - 1)];
        return step is Exception e ? Task.FromException<HttpResponseMessage>(e) : Task.FromResult(((Func<HttpResponseMessage>)step)());
    });

    public static FakeHandler Of(Func<Call, HttpResponseMessage> answer) => new((call, _, _) => Task.FromResult(answer(call)));

    /// <summary>Never answers until the request is cancelled, like a stalled connection.</summary>
    public static FakeHandler Hanging() => new(async (_, _, signal) =>
    {
        await Task.Delay(Timeout.Infinite, signal);
        throw new InvalidOperationException("unreachable");
    });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in request.Headers) headers[h.Key] = string.Join(", ", h.Value);
        if (request.Content != null)
            foreach (var h in request.Content.Headers) headers[h.Key] = string.Join(", ", h.Value);
        string? body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var call = new Call(request.RequestUri!.OriginalString, request.Method.Method, body, headers);
        int n;
        lock (calls)
        {
            n = calls.Count;
            calls.Add(call);
        }
        var response = await answer(call, n, cancellationToken);
        response.RequestMessage ??= request;
        return response;
    }
}

internal static class Reply
{
    public static Func<HttpResponseMessage> Bytes(byte[] data, int status = 200, params (string Name, string Value)[] headers) => () => Response(data, status, headers);

    public static Func<HttpResponseMessage> Text(string text, int status = 200) => () => Response(Encoding.UTF8.GetBytes(text), status);

    public static Func<HttpResponseMessage> Json(object value, int status = 200) => () => Response(JsonSerializer.SerializeToUtf8Bytes(value), status);

    public static HttpResponseMessage Response(byte[] data, int status = 200, params (string Name, string Value)[] headers)
    {
        var r = new HttpResponseMessage((HttpStatusCode)status) { Content = new ByteArrayContent(data) };
        r.Content.Headers.ContentLength = data.Length;
        foreach (var (name, value) in headers)
            if (!r.Headers.TryAddWithoutValidation(name, value)) r.Content.Headers.TryAddWithoutValidation(name, value);
        return r;
    }
}

internal static class Kit
{
    /// <summary>The repository folder: the one that holds public/demo.</summary>
    public static string RepoRoot
    {
        get
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "public", "demo"))) return d.FullName;
            throw new DirectoryNotFoundException("public/demo was not found above the test folder");
        }
    }

    public static string Public => Path.Combine(RepoRoot, "public");

    public static byte[] PublicFile(string path) => File.ReadAllBytes(Path.Combine(Public, path));

    public static string TempFolder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "firesim-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>An 8 or 16 bit PNG without filters (the chunk CRCs are left at zero: the decoder does not read them).</summary>
    public static byte[] Png(int width, int height, int channels, byte[] data, int depth = 8)
    {
        static void Chunk(Stream s, string type, byte[] body)
        {
            var head = new byte[8];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(head, body.Length);
            Encoding.ASCII.GetBytes(type, head.AsSpan(4));
            s.Write(head);
            s.Write(body);
            s.Write(new byte[4]);
        }

        var header = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = (byte)depth;
        header[9] = channels switch { 1 => 0, 2 => 4, 3 => 2, _ => 6 };
        int stride = width * channels * depth / 8;
        var rows = new MemoryStream();
        for (int y = 0; y < height; y++)
        {
            rows.WriteByte(0);
            rows.Write(data, y * stride, stride);
        }
        var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true)) z.Write(rows.ToArray());

        var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", packed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    /// <summary>A 256 × 256 Terrarium tile of one elevation.</summary>
    public static byte[] FlatTile(float metres)
    {
        var elevation = new float[256 * 256];
        Array.Fill(elevation, metres);
        return Png(256, 256, 3, TerrainTiles.EncodeTerrariumPixels(elevation));
    }

    public static async Task<T> Throws<T>(Func<Task> action) where T : Exception
    {
        try
        {
            await action();
        }
        catch (T e)
        {
            return e;
        }
        Assert.Fail($"{typeof(T).Name} was expected");
        throw new InvalidOperationException();
    }
}
