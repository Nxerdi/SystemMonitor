using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware.Native.Pawn;

public sealed class PawnIoException : Exception
{
    public int Win32Error { get; }

    public PawnIoException(string message, int win32Error = 0) : base(message) => Win32Error = win32Error;
}

/// <summary>
/// Один загруженный модуль драйвера PawnIO (https://pawnio.eu): подписанный драйвер
/// исполняет маленькие AMX-«блобы», каждый из которых даёт строго ограниченный набор
/// операций (чтение MSR, порты Super I/O, SMBus и т.д.). Это и есть то, на чём
/// стоит LibreHardwareMonitor 0.9.x; здесь тот же протокол без самого LHM.
///
/// Протокол (по IOCTL, без PawnIOLib.dll): открыть \\?\GLOBALROOT\Device\PawnIO,
/// загрузить блоб IOCTL_PIO_LOAD_BINARY, затем звать функции блоба по имени через
/// IOCTL_PIO_EXECUTE_FN — вход «имя[32 байта] + int64[]», выход int64[].
///
/// Один экземпляр = один handle = один блоб; вызовы сериализованы замком.
/// Драйвер должен быть установлен, процесс — запущен от администратора.
/// </summary>
public sealed class PawnIoModule : IDisposable
{
    private const uint DeviceType = 41394u << 16;
    private const uint IoctlLoadBinary = DeviceType | (0x821u << 2);
    private const uint IoctlExecute = DeviceType | (0x841u << 2);
    internal const int FunctionNameLength = 32;
    private const string DevicePath = @"\\?\GLOBALROOT\Device\PawnIO";

    private readonly SafeFileHandle _handle;
    private readonly object _gate = new();

    public string Name { get; }

    private PawnIoModule(string name, SafeFileHandle handle)
    {
        Name = name;
        _handle = handle;
    }

    /// <summary>
    /// Установлен ли драйвер PawnIO и доступно ли его устройство текущему процессу (нужны права администратора).
    /// Блоб не загружается — только открытие и закрытие устройства.
    /// </summary>
    public static bool IsDriverAvailable()
    {
        try
        {
            using var handle = CreateFile(DevicePath, FileAccess.ReadWrite, FileShare.ReadWrite, IntPtr.Zero,
                FileMode.Open, FileAttributes.Normal, IntPtr.Zero);
            return !handle.IsInvalid;
        }
        catch { return false; }
    }

    /// <summary>
    /// Загружает встроенный блоб (см. <see cref="PawnBlobs"/>), например "IntelMSR".
    /// Возвращает null, если драйвер не установлен/недоступен или блоб не принят —
    /// причина пишется в лог, исключение наружу не летит.
    /// </summary>
    public static PawnIoModule? TryLoad(string blobName)
    {
        try
        {
            var blob = PawnBlobs.Get(blobName);
            var handle = CreateFile(DevicePath, FileAccess.ReadWrite, FileShare.ReadWrite, IntPtr.Zero,
                FileMode.Open, FileAttributes.Normal, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                AppLog.Debug($"pawnio: драйвер недоступен ({new Win32Exception(Marshal.GetLastWin32Error()).Message})");
                handle.Dispose();
                return null;
            }

            if (!DeviceIoControl(handle, IoctlLoadBinary, blob, (uint)blob.Length, null, 0, out _, IntPtr.Zero))
            {
                var err = Marshal.GetLastWin32Error();
                AppLog.Warn($"pawnio: блоб {blobName} не загружен ({new Win32Exception(err).Message})");
                handle.Dispose();
                return null;
            }

            return new PawnIoModule(blobName, handle);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"pawnio: {blobName} — {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Вызывает функцию блоба. <paramref name="outLength"/> — сколько int64 ждём на выходе;
    /// вернётся ровно столько (недостающее добито нулями). Ошибка драйвера — PawnIoException.
    /// </summary>
    public long[] Execute(string function, ReadOnlySpan<long> input, int outLength)
    {
        var request = BuildExecuteInput(function, input);
        var response = new byte[checked(outLength * sizeof(long))];
        uint returned;
        bool ok;
        int err = 0;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_handle.IsClosed, this);
            ok = DeviceIoControl(_handle, IoctlExecute, request, (uint)request.Length,
                outLength == 0 ? null : response, (uint)response.Length, out returned, IntPtr.Zero);
            if (!ok) err = Marshal.GetLastWin32Error();
        }
        if (!ok)
            throw new PawnIoException($"{Name}.{function}: {new Win32Exception(err).Message} (0x{err:X})", err);

        var result = new long[outLength];
        Buffer.BlockCopy(response, 0, result, 0, (int)Math.Min(returned, (uint)response.Length) / sizeof(long) * sizeof(long));
        return result;
    }

    public long[] Execute(string function, int outLength, params long[] input) =>
        Execute(function, input.AsSpan(), outLength);

    /// <summary>Функция с одним результатом (самый частый случай).</summary>
    public long Read(string function, params long[] input) => Execute(function, input.AsSpan(), 1)[0];

    /// <summary>Функция без результата (запись, select и т.п.).</summary>
    public void Call(string function, params long[] input) => Execute(function, input.AsSpan(), 0);

    /// <summary>Как Read, но ошибку драйвера отдаёт значением, а не исключением.</summary>
    public bool TryRead(string function, out long value, params long[] input)
    {
        try { value = Read(function, input); return true; }
        catch (PawnIoException) { value = 0; return false; }
    }

    /// <summary>
    /// Входной буфер IOCTL: имя функции, добитое нулями до 32 байт (последний — всегда 0),
    /// и сразу за ним аргументы как little-endian int64. Вынесено ради тестов.
    /// </summary>
    internal static byte[] BuildExecuteInput(string function, ReadOnlySpan<long> input)
    {
        var name = Encoding.ASCII.GetBytes(function);
        if (name.Length >= FunctionNameLength)
            throw new ArgumentException($"имя функции длиннее {FunctionNameLength - 1} символов: {function}", nameof(function));
        var buffer = new byte[FunctionNameLength + input.Length * sizeof(long)];
        Buffer.BlockCopy(name, 0, buffer, 0, name.Length);
        for (var i = 0; i < input.Length; i++)
            BitConverter.TryWriteBytes(buffer.AsSpan(FunctionNameLength + i * sizeof(long)), input[i]);
        return buffer;
    }

    public void Dispose()
    {
        lock (_gate) _handle.Dispose();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string fileName, FileAccess access, FileShare share,
        IntPtr security, FileMode mode, FileAttributes attributes, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[]? input, uint inputSize,
        byte[]? output, uint outputSize, out uint bytesReturned, IntPtr overlapped);
}
