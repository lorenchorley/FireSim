// The memory a run can have now (the finer grids ask before a start): what Windows has free, and what this program still holds of the last run.
using System.Runtime.InteropServices;
using Fs.App.Contracts;

namespace Fs.Desktop;

public sealed partial class WindowsMemory(MainWindow window) : IOwnFinerGrids
{
    /// <summary>What the program and its web view hold on Setup before any run (309 MiB measured). OwnDetail.RUN_BYTES counts from there.</summary>
    private const long SetupBytes = 310L * 1024 * 1024;

    private (long At, double? Free) _last = (long.MinValue / 2, null);

    /// <summary>Setup asks several times for each picture it draws, and a look at every process costs some milliseconds: one answer serves for a second.</summary>
    public double? FreeMemory()
    {
        var now = Environment.TickCount64;
        if (now - _last.At >= 1000) _last = (now, Look());
        return _last.Free;
    }

    private double? Look()
    {
        var status = new Status { Length = (uint)Marshal.SizeOf<Status>() };
        // The page gives the memory of a run back within 15 s of its end; the next run uses it again.
        return GlobalMemoryStatusEx(ref status) ? status.FreePhysical + (double)Math.Max(0, window.MemoryHeld() - SetupBytes) : null;
    }

    /// <summary>MEMORYSTATUSEX.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Status
    {
        public uint Length;
        public uint Load;
        public ulong TotalPhysical;
        public ulong FreePhysical;
        public ulong TotalPageFile;
        public ulong FreePageFile;
        public ulong TotalVirtual;
        public ulong FreeVirtual;
        public ulong FreeExtendedVirtual;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref Status status);
}
