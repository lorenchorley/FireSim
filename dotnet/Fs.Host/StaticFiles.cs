// Serving the built app, safe against path traversal. Port of desktop/staticFiles.ts, with the URL path as Node's
// `new URL(url, 'http://host').pathname` reads it.
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace Fs.Host;

/// <summary><see cref="File"/> is set when <see cref="Status"/> is 200.</summary>
public readonly record struct Resolved(int Status, string File = "", long Size = 0, long MtimeMs = 0)
{
    public bool Ok => Status == 200;
}

public static class StaticFiles
{
    private static readonly Dictionary<string, string> Types = new(StringComparer.Ordinal)
    {
        [".html"] = "text/html; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".mjs"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".geojson"] = "application/geo+json; charset=utf-8",
        [".webmanifest"] = "application/manifest+json; charset=utf-8",
        [".map"] = "application/json; charset=utf-8",
        [".txt"] = "text/plain; charset=utf-8",
        [".svg"] = "image/svg+xml",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".ico"] = "image/x-icon",
        [".tif"] = "image/tiff",
        [".tiff"] = "image/tiff",
        [".wasm"] = "application/wasm",
        [".woff"] = "font/woff",
        [".woff2"] = "font/woff2",
        [".ttf"] = "font/ttf",
        [".bin"] = "application/octet-stream",
    };

    public static string ContentType(string file)
    {
        var name = Path.GetFileName(file);
        var dot = name.LastIndexOf('.');
        return dot > 0 && Types.TryGetValue(name[dot..].ToLowerInvariant(), out var t) ? t : "application/octet-stream";
    }

    /// <summary>The path of a request target, as the URL standard normalises it, or null when the target is not a URL.</summary>
    public static string? Pathname(string target)
    {
        var end = target.AsSpan().IndexOfAny('?', '#');
        var path = (end < 0 ? target : target[..end]).Replace('\\', '/');
        if (path.StartsWith("//", StringComparison.Ordinal))
        {
            // "//x/y" names the authority x.
            var rest = path.TrimStart('/');
            var slash = rest.IndexOf('/');
            if (rest.Length == 0) return null;
            path = slash < 0 ? "/" : rest[slash..];
        }
        else if (!path.StartsWith('/'))
        {
            var scheme = path.IndexOf("://", StringComparison.Ordinal);
            if (scheme < 0) return null;
            var slash = path.IndexOf('/', scheme + 3);
            path = slash < 0 ? "/" : path[slash..];
        }
        var segments = path[1..].Split('/');
        var kept = new List<string>(segments.Length);
        for (var i = 0; i < segments.Length; i++)
        {
            var s = segments[i];
            var dots = s.Replace("%2e", ".", StringComparison.OrdinalIgnoreCase);
            var last = i == segments.Length - 1;
            if (dots == "..")
            {
                if (kept.Count > 0) kept.RemoveAt(kept.Count - 1);
                if (last) kept.Add("");
            }
            else if (dots == ".")
            {
                if (last) kept.Add("");
            }
            else kept.Add(s);
        }
        return "/" + string.Join('/', kept);
    }

    /// <summary>decodeURIComponent: null for a bad escape or bytes that are not UTF-8.</summary>
    public static string? DecodeUriComponent(string s)
    {
        if (!s.Contains('%')) return s;
        var result = new StringBuilder(s.Length);
        var bytes = new List<byte>(4);
        for (var i = 0; i < s.Length;)
        {
            if (s[i] != '%')
            {
                if (!Flush()) return null;
                result.Append(s[i++]);
                continue;
            }
            if (i + 2 >= s.Length || !byte.TryParse(s.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var b)) return null;
            bytes.Add(b);
            i += 3;
        }
        return Flush() ? result.ToString() : null;

        bool Flush()
        {
            if (bytes.Count == 0) return true;
            var run = bytes.ToArray();
            if (!System.Text.Unicode.Utf8.IsValid(run)) return false;
            result.Append(Encoding.UTF8.GetString(run));
            bytes.Clear();
            return true;
        }
    }

    /// <summary>The file a URL path (no query, still percent-encoded) names under <paramref name="root"/>, or why not.</summary>
    public static Resolved Resolve(string root, string urlPath)
    {
        if (!urlPath.StartsWith('/')) return new Resolved(400);
        var decoded = DecodeUriComponent(urlPath);
        if (decoded is null || decoded.Contains('\0') || decoded.Contains('\\')) return new Resolved(400);
        var segments = decoded.Split('/').Where(s => s is not ("" or ".")).ToArray();
        if (segments.Contains("..")) return new Resolved(400);
        if (segments.Any(s => s.StartsWith('.'))) return new Resolved(404);
        // Windows drops a trailing dot or space and reads ':' and device names: none of these may name a file.
        if (OperatingSystem.IsWindows() && segments.Any(Aliased)) return new Resolved(404);
        try
        {
            var realRoot = RealPath(Path.GetFullPath(root));
            if (realRoot is null) return new Resolved(404);
            var prefix = Path.EndsInDirectorySeparator(realRoot) ? realRoot : realRoot + Path.DirectorySeparatorChar;
            var candidate = Path.GetFullPath(Path.Join([realRoot, .. segments]));
            if (candidate != realRoot && !candidate.StartsWith(prefix, StringComparison.Ordinal)) return new Resolved(400);
            var real = RealPath(candidate);
            if (real is null || (real != realRoot && !real.StartsWith(prefix, StringComparison.Ordinal))) return new Resolved(404); // a link that leads out
            if (Directory.Exists(real))
            {
                real = RealPath(Path.Join(real, "index.html"));
                if (real is null || !real.StartsWith(prefix, StringComparison.Ordinal)) return new Resolved(404);
            }
            var info = new FileInfo(real);
            if (!info.Exists || (info.Attributes & FileAttributes.Device) != 0) return new Resolved(404);
            var mtime = (long)Math.Floor((info.LastWriteTimeUtc - DateTime.UnixEpoch).TotalMilliseconds);
            return new Resolved(200, real, info.Length, mtime);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new Resolved(404);
        }
    }

    private static bool Aliased(string segment)
    {
        if (segment.Contains(':') || segment.EndsWith('.') || segment.EndsWith(' ')) return true;
        var stem = segment.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
            || (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(stem[3]));
    }

    /// <summary>realpath(3): the path with every link followed, or null when it does not exist.</summary>
    internal static string? RealPath(string full, int depth = 0)
    {
        if (depth > 40) return null;
        var root = Path.GetPathRoot(full) ?? "";
        var done = root;
        var parts = full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            var next = Path.Join(done, parts[i]);
            FileSystemInfo info = Directory.Exists(next) ? new DirectoryInfo(next) : new FileInfo(next);
            var link = info.LinkTarget;
            if (link is not null)
            {
                var target = Path.GetFullPath(link, done.Length == 0 ? "." : done);
                var resolved = RealPath(target, depth + 1);
                if (resolved is null) return null;
                done = resolved;
                continue;
            }
            if (!info.Exists) return null;
            done = next;
        }
        return done;
    }

    private static void SecurityHeaders(IHeaderDictionary h)
    {
        h.XContentTypeOptions = "nosniff";
        h["Referrer-Policy"] = "no-referrer";
    }

    private static async Task Plain(HttpContext ctx, int status, string text, string? allow = null)
    {
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-store";
        SecurityHeaders(ctx.Response.Headers);
        if (allow is not null) ctx.Response.Headers.Allow = allow;
        var bytes = Encoding.UTF8.GetBytes(text);
        ctx.Response.ContentLength = bytes.Length;
        if (!HttpMethods.IsHead(ctx.Request.Method)) await ctx.Response.Body.WriteAsync(bytes, ctx.RequestAborted);
    }

    /// <summary>Answer a GET or HEAD for a file of the app. <paramref name="target"/> is the request target as it came.</summary>
    public static async Task Serve(string root, HttpContext ctx, string target)
    {
        var method = ctx.Request.Method;
        if (method is not ("GET" or "HEAD"))
        {
            await Plain(ctx, 405, "Method not allowed\n", "GET, HEAD");
            return;
        }
        var pathname = Pathname(target);
        if (pathname is null)
        {
            await Plain(ctx, 400, "Bad request\n");
            return;
        }
        var r = Resolve(root, pathname);
        if (!r.Ok)
        {
            await Plain(ctx, r.Status, r.Status == 400 ? "Bad request\n" : "Not found\n");
            return;
        }
        var isIndex = r.File == Path.Join(RealPath(Path.GetFullPath(root)), "index.html");
        var etag = string.Create(CultureInfo.InvariantCulture, $"W/\"{r.Size:x}-{r.MtimeMs:x}\"");
        var h = ctx.Response.Headers;
        ctx.Response.ContentType = ContentType(r.File);
        // index.html names this build's files: never from a cache. Files under assets/ are named by their hash.
        h.CacheControl = isIndex ? "no-store" : pathname.StartsWith("/assets/", StringComparison.Ordinal) ? "public, max-age=31536000, immutable" : "no-cache";
        SecurityHeaders(h);
        if (!isIndex) h.ETag = etag;
        if (!isIndex && ctx.Request.Headers.IfNoneMatch.ToString() == etag)
        {
            ctx.Response.StatusCode = 304;
            return;
        }
        ctx.Response.ContentLength = r.Size;
        // An empty file is not opened: a named pipe has size 0 too, and opening one blocks.
        if (method == "HEAD" || r.Size == 0) return;
        try
        {
            await using var file = new FileStream(r.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, true);
            var buffer = new byte[64 * 1024];
            for (var left = r.Size; left > 0;)
            {
                var n = await file.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), ctx.RequestAborted);
                if (n == 0) break;
                await ctx.Response.Body.WriteAsync(buffer.AsMemory(0, n), ctx.RequestAborted);
                left -= n;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            ctx.Abort();
        }
    }
}
