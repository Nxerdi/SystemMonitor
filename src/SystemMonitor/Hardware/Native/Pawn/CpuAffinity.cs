using System.Runtime.InteropServices;

namespace SystemMonitor.Hardware.Native.Pawn;

/// <summary>
/// MSR читается на том логическом процессоре, на котором выполняется поток, поэтому
/// для «температура ядра N» поток надо временно прикрепить к ядру N.
/// Использование: <c>using (CpuAffinity.Pin(cpu)) { ...чтение MSR... }</c> — прежняя маска возвращается в Dispose.
/// </summary>
public static class CpuAffinity
{
    /// <summary>Прикрепляет текущий поток к логическому процессору с номером <paramref name="logicalCpu"/> (группы по 64).</summary>
    public static IDisposable Pin(int logicalCpu)
    {
        var target = new GroupAffinity
        {
            Mask = (UIntPtr)(1UL << (logicalCpu % 64)),
            Group = (ushort)(logicalCpu / 64),
        };
        return SetThreadGroupAffinity(GetCurrentThread(), ref target, out var previous)
            ? new Restore(previous)
            : NoOp.Instance;
    }

    private sealed class Restore : IDisposable
    {
        private GroupAffinity _previous;
        public Restore(GroupAffinity previous) => _previous = previous;
        public void Dispose() => SetThreadGroupAffinity(GetCurrentThread(), ref _previous, out _);
    }

    private sealed class NoOp : IDisposable
    {
        public static readonly NoOp Instance = new();
        public void Dispose() { }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GroupAffinity
    {
        public UIntPtr Mask;
        public ushort Group;
        public ushort Reserved0, Reserved1, Reserved2;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetThreadGroupAffinity(IntPtr thread, ref GroupAffinity affinity, out GroupAffinity previous);
}
