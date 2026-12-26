// The memory Windows can give to programs now (the finer grids ask before a start).
using System.Runtime.InteropServices;
using Fs.App.Contracts;

namespace Fs.Desktop;

public sealed partial class WindowsMemory : IOwnFinerGrids
{
    public double? FreeMemory()
    {
        var status = new Status { Length = (uint)Marshal.SizeOf<Status>() };
        return GlobalMemoryStatusEx(ref status) ? status.FreePhysical : null;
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
