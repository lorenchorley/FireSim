// Where the recorded samples of the TypeScript are, and how to read their files. See Probes/README.md.
using System.IO.Compression;

namespace Fs.Solver.Tests.Probes;

public static class Samples
{
    /// <summary>The folder of the full recordings (<c>FIX</c>, /work/fixtures in the container), or null.</summary>
    public static string? Fix => Folder(Environment.GetEnvironmentVariable("FIX"));

    /// <summary>
    /// Snapshot frames made by ts-export with <c>--keep all</c>: <c>snaps/</c> under <see cref="Fix"/>, or the folder of
    /// <c>FS_SNAPS</c> when it is set. Null when there is neither.
    /// </summary>
    public static string? Snapshots =>
        Folder(Environment.GetEnvironmentVariable("FS_SNAPS")) ?? (Fix is { } fix ? Folder(Path.Combine(fix, "snaps")) : null);

    /// <summary>The committed goldens of the probes: dotnet/ts-export/probes/goldens.</summary>
    public static string Goldens => Path.Combine(DotnetRoot, "ts-export", "probes", "goldens");

    /// <summary>The small frames of this project, made by Probes/make-frames.mjs.</summary>
    public static string Frames => Path.Combine(DotnetRoot, "Fs.Solver.Tests", "Probes", "goldens");

    /// <summary>The <c>dotnet/</c> folder, found above the test binaries.</summary>
    public static string DotnetRoot { get; } = FindRoot();

    /// <summary>The bytes of a file; a .gz file is unpacked.</summary>
    public static byte[] Bytes(string path)
    {
        if (!path.EndsWith(".gz", StringComparison.Ordinal)) return File.ReadAllBytes(path);
        using var gz = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var copy = new MemoryStream();
        gz.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>Every recorded file of that name under <see cref="Fix"/> and <see cref="Snapshots"/>, in path order.</summary>
    public static List<string> Recorded(string pattern)
    {
        var found = new List<string>();
        foreach (string? root in new[] { Fix, Snapshots })
        {
            if (root == null) continue;
            found.AddRange(Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories));
        }
        found.Sort(StringComparer.Ordinal);
        return [.. found.Distinct(StringComparer.Ordinal)]; // Snapshots is usually inside Fix
    }

    private static string? Folder(string? path) => !string.IsNullOrEmpty(path) && Directory.Exists(path) ? path : null;

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FireSim.slnx"))) return dir.FullName;
        throw new DirectoryNotFoundException("No FireSim.slnx above " + AppContext.BaseDirectory);
    }
}
