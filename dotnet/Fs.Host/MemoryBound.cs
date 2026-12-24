// The memory a session may use: the default of --max-session-mib. Port of desktop/memoryBound.ts.
namespace Fs.Host;

public static class MemoryBound
{
    public const long Mib = 1024 * 1024;
    public const double SessionMemoryShare = 0.6;
    public const int MinDefaultSessionMib = 256;

    public static double AvailableMemory(double totalBytes, double? constrainedBytes = null) =>
        constrainedBytes is > 0 && constrainedBytes < totalBytes ? constrainedBytes.Value : totalBytes;

    public static long DefaultMaxSessionMib(double totalBytes, double maxSessions) =>
        (long)Math.Max(MinDefaultSessionMib, Math.Floor(SessionMemoryShare * totalBytes / Mib / Math.Max(1, Math.Floor(maxSessions))));
}
