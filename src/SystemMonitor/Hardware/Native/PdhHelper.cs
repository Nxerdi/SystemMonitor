using System.Runtime.InteropServices;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware.Native;

/// Minimal PDH wrapper using localized-independent English counter paths.
public sealed class PdhQuery : IDisposable
{
    private IntPtr _query = IntPtr.Zero;
    private readonly List<IntPtr> _counters = new();
    private readonly string[] _counterPaths;
    private bool _primed;

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhOpenQueryW(string? source, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern int PdhAddEnglishCounterW(IntPtr query, string path, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern int PdhCollectQueryData(IntPtr query);

    // буфер — IntPtr, а НЕ byte[]: см. комментарий в ReadFormatted
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static extern int PdhGetFormattedCounterArrayDouble(IntPtr counter, uint format, ref int bufferSize, out int itemCount, IntPtr buffer);

    [DllImport("pdh.dll")]
    private static extern int PdhCloseQuery(IntPtr query);

    private const int PDH_FMT_DOUBLE = 0x200;
    private const int PDH_MORE_DATA = unchecked((int)0x800007D2);
    private const int PDH_INVALID_DATA = unchecked((int)0xC0000BC6);
    private const int PDH_CALC_NEGATIVE_DENOMINATOR = unchecked((int)0x800007D6);
    private const int PDH_CSTATUS_VALID_DATA = 0;
    private const int PDH_CSTATUS_NEW_DATA = 1;

    public sealed class Value
    {
        public string Instance = "";
        public double Double;
    }

    public PdhQuery(params string[] englishCounterPaths)
    {
        _counterPaths = englishCounterPaths;
        var st = PdhOpenQueryW(null, IntPtr.Zero, out _query);
        if (st != 0) throw new InvalidOperationException($"PdhOpenQuery failed: 0x{st:X}");
        foreach (var p in englishCounterPaths)
        {
            st = PdhAddEnglishCounterW(_query, p, IntPtr.Zero, out var c);
            if (st != 0)
            {
                AppLog.Debug($"pdh counter unavailable: {p} (0x{st:X})");
                _counters.Add(IntPtr.Zero);
            }
            else _counters.Add(c);
        }
    }

    /// Collect once; call at steady interval. First call only primes.
    public void Collect()
    {
        if (_query == IntPtr.Zero) return;
        PdhCollectQueryData(_query);
        if (!_primed) _primed = true;
    }

    public bool Primed => _primed;

    /// Formatted values of counter i (wildcard expanded). Empty before priming/2nd collect.
    public List<Value> ReadFormatted(int counterIndex)
    {
        var result = new List<Value>();
        if (_query == IntPtr.Zero || !_primed) return result;
        if (counterIndex >= _counters.Count || _counters[counterIndex] == IntPtr.Zero) return result;

        int size = 0, count = 0;
        var st = PdhGetFormattedCounterArrayDouble(_counters[counterIndex], PDH_FMT_DOUBLE, ref size, out count, IntPtr.Zero);
        if (st != PDH_MORE_DATA || size <= 0) return result;

        // Буфер ОБЯЗАН быть неуправляемым. PDH кладёт в него не только массив
        // структур, но и сами имена экземпляров, а в поле name пишет абсолютный
        // адрес внутрь этого же буфера. Управляемый byte[] маршаллер закрепляет
        // только на время вызова; после возврата сборщик мусора вправе его
        // переместить, и сохранённые адреса начинают указывать в чужую память —
        // PtrToStringUni роняет процесс с AccessViolationException. Проявляется
        // редко и всегда на самом большом массиве (GPU Engine: экземпляр на процесс),
        // выглядит как «приложение само перезапускается раз в пару дней».
        var buf = Marshal.AllocHGlobal(size);
        try
        {
            st = PdhGetFormattedCounterArrayDouble(_counters[counterIndex], PDH_FMT_DOUBLE, ref size, out count, buf);
            if (st != 0) return result;

            int itemSize = IntPtr.Size == 8 ? 24 : 16; // PDH_FMT_COUNTERVALUE_ITEM_W { LPWSTR name; DWORD CStatus; pad; double }
            for (int i = 0; i < count; i++)
            {
                var item = IntPtr.Add(buf, i * itemSize);
                var namePtr = Marshal.ReadIntPtr(item);
                if (namePtr == IntPtr.Zero) continue;
                int cstatus = Marshal.ReadInt32(item, IntPtr.Size);
                if (cstatus != PDH_CSTATUS_VALID_DATA && cstatus != PDH_CSTATUS_NEW_DATA) continue;
                double d = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, IntPtr.Size + 8));
                if (double.IsNaN(d) || double.IsInfinity(d)) continue;
                result.Add(new Value { Instance = Marshal.PtrToStringUni(namePtr) ?? "", Double = d });
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
        return result;
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero)
        {
            PdhCloseQuery(_query);
            _query = IntPtr.Zero;
        }
    }
}
