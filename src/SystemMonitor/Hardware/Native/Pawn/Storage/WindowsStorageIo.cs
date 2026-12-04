using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SystemMonitor.Hardware.Native.Pawn.Storage;

public sealed class WindowsStorageIo : IStorageIo
{
    private const uint QueryProperty = 0x002D1400;
    private const uint GetDeviceNumber = 0x002D1080;
    private const uint DiskLength = 0x0007405C;
    private const uint VolumeExtents = 0x00560000;
    private const uint AtaPassThrough = 0x0004D02C;

    public IEnumerable<StorageDeviceInfo> Discover()
    {
        if (!OperatingSystem.IsWindows()) yield break;
        for (int number = 0; number < 256; number++)
        {
            using var handle = Open($@"\\.\PhysicalDrive{number}");
            if (handle.IsInvalid) continue;
            var deviceNumber = new byte[12];
            if (!Control(handle, GetDeviceNumber, Array.Empty<byte>(), deviceNumber, out int numberSize) ||
                numberSize < 12 || U32(deviceNumber, 4) != number) continue;
            var query = new byte[1024];
            if (!Control(handle, QueryProperty, DescriptorQuery(), query, out int count) || count < 36) continue;
            uint bus = U32(query, 28);
            if (bus is not (17 or 11 or 3)) continue;
            string vendor = DescriptorString(query, (int)U32(query, 12));
            string product = DescriptorString(query, (int)U32(query, 16));
            string model = bus == 17 || product.StartsWith(vendor, StringComparison.OrdinalIgnoreCase)
                ? product : string.Join(' ', new[] { vendor, product }.Where(s => s.Length > 0));
            if (model.Length == 0) model = $"PhysicalDrive{number}";
            var length = new byte[8];
            ulong capacity = Control(handle, DiskLength, Array.Empty<byte>(), length, out int size) && size >= 8
                ? BinaryPrimitives.ReadUInt64LittleEndian(length) : 0;
            yield return new StorageDeviceInfo(number, model, bus == 17, capacity);
        }
    }

    public byte[]? ReadNvmeLog(int number) => ProtocolQuery(number, 2, 2, 512, 50)
        ?? ProtocolQuery(number, 2, 2, 512, 49);

    public byte[]? ReadNvmeIdentify(int number) => ProtocolQuery(number, 1, 1, 4096, 49)
        ?? ProtocolQuery(number, 1, 1, 4096, 50);

    public byte[]? ReadAtaSmart(int number, bool thresholds)
    {
        using var handle = Open($@"\\.\PhysicalDrive{number}", writeAccess: true);
        if (handle.IsInvalid || !PoweredOn(handle)) return null;
        int task = IntPtr.Size == 8 ? 40 : 32;
        int header = task + 8;
        var data = new byte[header + 512];
        Put16(data, 0, (ushort)header);
        Put16(data, 2, 0x02); // ATA_FLAGS_DATA_IN; только SMART READ DATA/THRESHOLDS.
        Put32(data, 8, 512);
        Put32(data, 12, 5);
        if (IntPtr.Size == 8) BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(24), (ulong)header);
        else Put32(data, 20, (uint)header);
        // CurrentTaskFile = IDEREGS: Features, SectorCount, SectorNumber, CylLow, CylHigh, DriveHead, Command, Reserved.
        // SMART READ DATA / READ THRESHOLDS: Features D0/D1, Count 1, CylLow 4Fh, CylHigh C2h, Command B0h.
        data[task + 0] = thresholds ? (byte)0xD1 : (byte)0xD0;
        data[task + 1] = 1;
        data[task + 2] = 1;
        data[task + 3] = 0x4F;
        data[task + 4] = 0xC2;
        data[task + 6] = 0xB0;
        // После выполнения в этом же массиве лежат регистры результата: Error — [0], Status — [6].
        return Control(handle, AtaPassThrough, data, data, out int count, header) &&
            count >= header + 512 && (data[task + 6] & 0x21) == 0
            ? data.AsSpan(header, 512).ToArray() : null;
    }

    public StorageSpace? ReadSpace(int number, ulong capacityBytes)
    {
        if (capacityBytes == 0) return null;
        ulong free = 0;
        bool any = false;
        foreach (var volume in Volumes())
        {
            using var handle = Open(volume.TrimEnd('\\'));
            if (handle.IsInvalid) continue;
            var extents = new byte[4096];
            if (!Control(handle, VolumeExtents, Array.Empty<byte>(), extents, out int count) || count < 32) continue;
            int extentCount = (int)U32(extents, 0);
            // VOLUME_DISK_EXTENTS содержит выровненный массив DISK_EXTENT (24 байта).
            if (extentCount != 1 || U32(extents, 8) != number) continue;
            if (!GetDiskFreeSpaceEx(volume, out _, out _, out ulong freeBytes)) continue;
            free += freeBytes;
            any = true;
        }
        return any ? new StorageSpace(free, capacityBytes) : null;
    }

    private static byte[]? ProtocolQuery(int number, uint dataType, uint request, int length, uint property)
    {
        using var handle = Open($@"\\.\PhysicalDrive{number}");
        if (handle.IsInvalid) return null;
        var buffer = new byte[48 + length];
        Put32(buffer, 0, property); // StorageDevice/AdapterProtocolSpecificProperty.
        Put32(buffer, 8, 3);  // ProtocolTypeNvme.
        Put32(buffer, 12, dataType);
        Put32(buffer, 16, request);
        Put32(buffer, 24, 40); // Смещение данных от STORAGE_PROTOCOL_SPECIFIC_DATA.
        Put32(buffer, 28, (uint)length);
        if (!Control(handle, QueryProperty, buffer, buffer, out int count, 48) || count < 48) return null;
        if (U32(buffer, 8) != 3 || U32(buffer, 12) != dataType) return null;
        uint offset = U32(buffer, 24), actual = U32(buffer, 28);
        if (offset < 40 || actual < length || 8UL + offset + (uint)length > (uint)count) return null;
        return buffer.AsSpan((int)(8 + offset), length).ToArray();
    }

    private static byte[] DescriptorQuery()
    {
        // STORAGE_PROPERTY_QUERY целиком (PropertyId, QueryType, AdditionalParameters[1] + выравнивание) = 12 байт:
        // StorageDeviceProperty (0), PropertyStandardQuery (0). Короткий буфер многие драйверы отвергают.
        return new byte[12];
    }

    private static string DescriptorString(byte[] descriptor, int offset)
    {
        if (offset <= 0 || offset >= descriptor.Length) return "";
        int end = Array.IndexOf(descriptor, (byte)0, offset);
        if (end < 0) end = descriptor.Length;
        return Encoding.ASCII.GetString(descriptor, offset, end - offset).Trim();
    }

    private static IEnumerable<string> Volumes()
    {
        var name = new StringBuilder(260);
        IntPtr search = FindFirstVolume(name, name.Capacity);
        if (search == new IntPtr(-1)) yield break;
        try
        {
            do { yield return name.ToString(); name.Clear(); }
            while (FindNextVolume(search, name, name.Capacity));
        }
        finally { FindVolumeClose(search); }
    }

    private static bool PoweredOn(SafeFileHandle handle) =>
        GetDevicePowerState(handle, out bool on) && on;

    private static SafeFileHandle Open(string path, bool writeAccess = false) =>
        CreateFile(path, writeAccess ? 0xC0000000 : 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);

    private static bool Control(SafeFileHandle handle, uint code, byte[] input, byte[] output, out int count, int inputLength = -1) =>
        DeviceIoControl(handle, code, input, inputLength < 0 ? input.Length : inputLength,
            output, output.Length, out count, IntPtr.Zero);

    private static uint U32(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4));
    private static void Put32(byte[] bytes, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
    private static void Put16(byte[] bytes, int offset, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset, 2), value);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle handle, uint code, [In, Out] byte[] input, int inputSize,
        [In, Out] byte[] output, int outputSize, out int returned, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDevicePowerState(SafeFileHandle handle, [MarshalAs(UnmanagedType.Bool)] out bool on);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstVolume(StringBuilder name, int length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindNextVolume(IntPtr search, StringBuilder name, int length);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindVolumeClose(IntPtr search);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceEx(string path, out ulong available, out ulong total, out ulong free);
}
