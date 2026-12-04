using System.Runtime.InteropServices;

namespace SystemMonitor.Hardware.Native.Tuning;

public sealed record VfPoint(int Index, int VoltageUv, int FrequencyKhz, int OffsetKhz);
public sealed record VfEdit(int Index, int VoltageUv, int OffsetKhz);
public sealed record VfCurve(List<VfPoint> Points);

/// <summary>
/// NVAPI ClkVfPoints interface. These private entry points are version-checked and optional;
/// unsupported/ambiguous layouts never enable writes. Buffer layouts cross-checked against
/// Demion/nvapioc and vuplea/simple-nvidia-undervolt, then verified on the test RTX 3060.
/// </summary>
public sealed class NvidiaVfCurve : IDisposable
{
    private const int MaskSize = 6188, StatusSize = 7208, TableSize = 9248;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Query(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Init();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Enumerate([Out] IntPtr[] handles, out int count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Bus(IntPtr gpu, out uint bus);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Call(IntPtr gpu, [In, Out] byte[] data);
    private IntPtr _library;
    private Query? _query;
    private bool _started;
    private bool _tried;
    public string Unavailable { get; private set; } = "Кривая V/F не предоставлена драйвером этой карты.";
    public sealed record Snapshot(VfCurve Curve, byte[] Table);
    private T? Fn<T>(uint id) where T : Delegate
    {
        var pointer = _query?.Invoke(id) ?? IntPtr.Zero;
        return pointer == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(pointer);
    }
    private void Open()
    {
        if (_tried) return;
        _tried = true;
        if (!OperatingSystem.IsWindows() || !NativeLibrary.TryLoad(Path.Combine(Environment.SystemDirectory, "nvapi64.dll"), out _library)) return;
        if (!NativeLibrary.TryGetExport(_library, "nvapi_QueryInterface", out var ptr)) return;
        _query = Marshal.GetDelegateForFunctionPointer<Query>(ptr);
        var init = Fn<Init>(0x0150E828);
        _started = init is not null && init() == 0;
    }
    private IntPtr Gpu(uint bus)
    {
        Open();
        if (!_started) throw new InvalidOperationException("NVAPI недоступен. Управление V/F отключено.");
        var getBus = Fn<Bus>(0x1BE0B8E5) ?? throw new InvalidOperationException("Не удалось сопоставить GPU по PCI bus.");
        var found = new HashSet<IntPtr>();
        foreach (uint id in new uint[] { 0xE5AC921F, 0xD9930B07 })
        {
            var enumerate = Fn<Enumerate>(id); var handles = new IntPtr[64];
            if (enumerate is null || enumerate(handles, out int n) != 0 || n is < 0 or > 64) continue;
            for (int i = 0; i < n; i++) if (getBus(handles[i], out uint candidate) == 0 && candidate == bus) found.Add(handles[i]);
        }
        if (found.Count != 1) throw new InvalidOperationException("NVAPI не обнаружил однозначно эту карту. Управление V/F отключено.");
        var gpu = found.Single();
        var architecture = new byte[16]; BitConverter.GetBytes(16 | (2 << 16)).CopyTo(architecture, 0);
        var getArchitecture = Fn<Call>(0xD8265D24);
        if (getArchitecture is null || getArchitecture(gpu, architecture) != 0 || BitConverter.ToUInt32(architecture, 4) < 0x160)
            throw new InvalidOperationException("В первой версии редактора V/F поддерживаются Turing и новее. Схема единиц более ранней карты не подтверждена.");
        return gpu;
    }
    private byte[] Read(IntPtr gpu, uint id, int size, byte[]? mask = null)
    {
        var data = new byte[size]; BitConverter.GetBytes(size | (1 << 16)).CopyTo(data, 0);
        if (mask is not null) Array.Copy(mask, 4, data, 4, 32);
        int status = (Fn<Call>(id) ?? throw new InvalidOperationException("Драйвер не предоставляет редактор V/F."))(gpu, data);
        if (status != 0) throw new InvalidOperationException($"Кривая V/F недоступна: NVAPI {status}.");
        return data;
    }
    private Snapshot ReadSnapshot(IntPtr gpu)
    {
        if (Fn<Call>(0x0733E009) is null) throw new InvalidOperationException("Запись кривой V/F не поддерживается.");
        var mask = Read(gpu, 0x507B4B59, MaskSize);
        var status = Read(gpu, 0x21537AD4, StatusSize, mask);
        var table = Read(gpu, 0x23F1B133, TableSize, mask);
        var points = new List<VfPoint>(); int previous = 0;
        for (int i = 0; i < 255; i++)
        {
            int pos = 68 + i * 28;
            int type = BitConverter.ToInt32(status, pos), khz = BitConverter.ToInt32(status, pos + 4), uv = BitConverter.ToInt32(status, pos + 8);
            if (type != 0 || uv is < 300000 or > 1300000 || uv <= previous) break;
            if (khz is < 100000 or > 4000000) throw new InvalidOperationException("Драйвер возвращает переходное состояние V/F. Повторите чтение.");
            previous = uv;
            points.Add(new(i, uv, khz, BitConverter.ToInt32(table, DeltaPosition(i))));
        }
        if (points.Count is < 20 or > 200) throw new InvalidOperationException("Неизвестный формат кривой V/F. Запись заблокирована.");
        return new(new(points), table);
    }
    public Snapshot? TryRead(uint? bus)
    {
        if (bus is null) return null;
        try { return ReadSnapshot(Gpu(bus.Value)); }
        catch (Exception ex) { Unavailable = ex.Message; return null; }
    }
    private static int DeltaPosition(int index) => checked(88 + index * 36);
    public static void Validate(VfCurve curve, IReadOnlyList<VfEdit> edits)
    {
        if (edits.Count != curve.Points.Count || edits.Count is < 20 or > 200) throw new ArgumentException("Нужна полная кривая именно этой карты.");
        for (int i = 0; i < edits.Count; i++)
        {
            var edit = edits[i]; var point = curve.Points[i];
            if (edit.Index != point.Index || edit.VoltageUv != point.VoltageUv) throw new ArgumentException("Точки V/F изменились. Перечитайте кривую перед применением.");
            if (edit.OffsetKhz is < -1000000 or > 1000000 || (i == 0 && edit.OffsetKhz != point.OffsetKhz))
                throw new ArgumentException("Недопустимое смещение точки V/F; первая точка защищена от изменения.");
            long target = (long)point.FrequencyKhz - point.OffsetKhz + edit.OffsetKhz;
            if (target is < 100000 or > 4000000) throw new ArgumentException("Частота точки V/F выходит за границы редактора.");
        }
    }
    public void Apply(uint bus, List<VfEdit> edits)
    {
        var gpu = Gpu(bus); var snapshot = ReadSnapshot(gpu); Validate(snapshot.Curve, edits);
        if (edits.Select(e => e.OffsetKhz).SequenceEqual(snapshot.Curve.Points.Select(p => p.OffsetKhz))) return;
        var changed = (byte[])snapshot.Table.Clone();
        foreach (var edit in edits) BitConverter.GetBytes(edit.OffsetKhz).CopyTo(changed, DeltaPosition(edit.Index));
        int result = Fn<Call>(0x0733E009)!(gpu, changed);
        if (result != 0) throw new InvalidOperationException($"Не удалось применить кривую V/F: NVAPI {result}.");
        var actual = ReadSnapshot(gpu);
        if (!edits.Select(e => e.OffsetKhz).SequenceEqual(actual.Curve.Points.Select(p => p.OffsetKhz)))
            throw new InvalidOperationException("Драйвер не подтвердил точки V/F. Требуется откат.");
    }
    public void Restore(uint bus, VfCurve curve, byte[] table)
    {
        if (table.Length != TableSize || BitConverter.ToInt32(table) != (TableSize | (1 << 16))) throw new InvalidOperationException("Повреждён снимок V/F.");
        var gpu = Gpu(bus); var current = ReadSnapshot(gpu);
        if (!curve.Points.Select(p => (p.Index, p.VoltageUv)).SequenceEqual(current.Curve.Points.Select(p => (p.Index, p.VoltageUv))))
            throw new InvalidOperationException("Карта/формат V/F изменились. Старый снимок не применён.");
        int result = Fn<Call>(0x0733E009)!(gpu, (byte[])table.Clone());
        if (result != 0) throw new InvalidOperationException($"Не удалось восстановить V/F: NVAPI {result}.");
        var actual = ReadSnapshot(gpu);
        if (!curve.Points.Select(p => p.OffsetKhz).SequenceEqual(actual.Curve.Points.Select(p => p.OffsetKhz)))
            throw new InvalidOperationException("Восстановление всех точек V/F не подтверждено.");
    }
    public void Dispose()
    {
        if (_started) { try { Fn<Init>(0xD22BDD7E)?.Invoke(); } catch { } }
        _started = false; _query = null;
        if (_library != IntPtr.Zero) NativeLibrary.Free(_library);
        _library = IntPtr.Zero;
    }
}
