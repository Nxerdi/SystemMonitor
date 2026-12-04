using System.Runtime.InteropServices;

namespace SystemMonitor.Hardware;

/// Win32 GlobalMemoryStatusEx fallback when LHM has no memory hardware.
public static class NativeMemory
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    /// (loadPct, totalBytes, availBytes)
    public static (double load, ulong total, ulong avail)? Read()
    {
        try
        {
            var st = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (!GlobalMemoryStatusEx(ref st)) return null;
            return (st.dwMemoryLoad, st.ullTotalPhys, st.ullAvailPhys);
        }
        catch
        {
            return null;
        }
    }
}
