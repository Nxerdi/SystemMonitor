// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
using System.Buffers.Binary;

namespace SystemMonitor.Hardware.Native.Pawn.Storage;

public static class StorageDecoder
{
    // Сверено вживую с LHM (Samsung 970 EVO Plus): Data Read/Written у него в ГиБ (2^30), а не в ГБ;
    // пороги Warning/Critical — K − 273,15 с отбрасыванием дробной части (358 K → 84, не 85).
    private const double GiB = 1_073_741_824d;

    public static HardwareDto? Decode(StorageDeviceInfo device, byte[] smart, byte[]? identify, byte[]? thresholds, StorageSpace? space)
    {
        if (smart.Length < 512 || !smart.AsSpan(0, 512).ContainsAnyExcept((byte)0)) return null;
        string id = $"/{(device.Nvme ? "nvme" : "hdd")}/{device.Number}";
        var node = new HardwareDto { Identifier = id, Name = device.Model, Type = "storage" };
        if (device.Nvme) DecodeNvme(node, smart, identify);
        else DecodeAta(node, smart, thresholds);
        AddSpace(node, space, device.CapacityBytes);
        return node.Sensors.Count == 0 ? null : node;
    }

    private static void DecodeNvme(HardwareDto node, byte[] log, byte[]? identify)
    {
        ushort composite = Word(log, 1);
        if (composite > 273) Add(node, "Temperature", 0, "Composite Temperature", composite - 273);
        for (int i = 0; i < 8; i++)
        {
            ushort kelvin = Word(log, 200 + i * 2);
            if (kelvin > 273) Add(node, "Temperature", i + 1, $"Temperature #{i + 1}", kelvin - 273.15);
        }
        if (identify is { Length: >= 270 })
        {
            ushort warning = Word(identify, 266), critical = Word(identify, 268);
            if (warning > 273) Add(node, "Temperature", 10, "Warning Temperature", Math.Floor(warning - 273.15));
            if (critical > 273) Add(node, "Temperature", 11, "Critical Temperature", Math.Floor(critical - 273.15));
        }
        Add(node, "Level", 20, "Life", 100 - log[5]);
        Add(node, "Data", 21, "Data Read", Counter(log, 32) * 512000d / GiB);
        Add(node, "Data", 22, "Data Written", Counter(log, 48) * 512000d / GiB);
        Add(node, "Factor", 23, "Power On Count", Counter(log, 112));
        Add(node, "Factor", 24, "Power On Hours", Counter(log, 128));
        Add(node, "Level", 100, "Available Spare", log[3]);
        Add(node, "Level", 101, "Available Spare Threshold", log[4]);
        Add(node, "Level", 102, "Percentage Used", log[5]);
    }

    private static void DecodeAta(HardwareDto node, byte[] smart, byte[]? thresholds)
    {
        // SMART READ DATA: два байта версии, затем 30 записей по 12 байт.
        var attributes = new Dictionary<byte, (byte Current, ulong Raw)>();
        for (int i = 0; i < 30; i++)
        {
            int offset = 2 + i * 12;
            byte id = smart[offset];
            if (id == 0 || id == 0xFF) continue;
            ulong raw = 0;
            for (int j = 0; j < 6; j++) raw |= (ulong)smart[offset + 5 + j] << (8 * j);
            attributes[id] = (smart[offset + 3], raw);
        }
        if (attributes.TryGetValue(0xC2, out var temp) || attributes.TryGetValue(0xBE, out temp))
        {
            int celsius = (int)(temp.Raw & 0xFF);
            if (celsius is > 0 and < 150) Add(node, "Temperature", 0, "Temperature", celsius);
        }
        if (attributes.TryGetValue(0x0C, out var cycles)) Add(node, "Factor", 23, "Power On Count", cycles.Raw);
        if (attributes.TryGetValue(0x09, out var hours)) Add(node, "Factor", 24, "Power On Hours", hours.Raw);

        // Нормализованная шкала износa зависит от профиля вендора. Без него Life не выводим.
        _ = thresholds;
    }

    private static void AddSpace(HardwareDto node, StorageSpace? space, ulong capacityBytes)
    {
        if (space is { TotalBytes: > 0 })
        {
            Add(node, "Load", 30, "Used Space", 100d * (space.TotalBytes - Math.Min(space.FreeBytes, space.TotalBytes)) / space.TotalBytes);
            Add(node, "Data", 31, "Free Space", space.FreeBytes / 1_000_000_000d);
        }
        if (capacityBytes > 0) Add(node, "Data", 32, "Total Space", capacityBytes / 1_000_000_000d);
    }

    private static ushort Word(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2));

    private static double Counter(byte[] bytes, int offset)
    {
        // NVMe хранит 128 бит; double позволяет показать большие счётчики без переполнения ulong.
        double value = 0;
        for (int i = 15; i >= 0; i--) value = value * 256 + bytes[offset + i];
        return value;
    }

    private static void Add(HardwareDto node, string type, int index, string name, double value) =>
        node.Sensors.Add(new SensorDto
        {
            Identifier = $"{node.Identifier}/{type.ToLowerInvariant()}/{index}",
            Parent = node.Identifier,
            Type = type,
            Name = name,
            Value = (float)value
        });
}
