using SystemMonitor.Models;

namespace SystemMonitor.Hardware.Smart;

/// <summary>
/// Разбор ATA SMART-структур из WMI (root\WMI, MSStorageDriver_FailurePredict*).
/// Чистые функции — покрыты тестами, никаких обращений к железу.
/// Формат VendorSpecific: [0..1] revision, далее 30 записей по 12 байт:
/// id, flags(2), value, worst, raw(6), reserved. Пороги — тот же layout,
/// но во втором байте записи лежит threshold.
/// </summary>
public static class AtaSmart
{
    public const int EntrySize = 12;
    public const int FirstEntryOffset = 2;
    public const int MaxEntries = 30;

    /// Атрибуты, ненулевое сырое значение которых означает деградацию носителя.
    private static readonly HashSet<int> CriticalIds = new() { 5, 10, 184, 187, 188, 196, 197, 198, 199, 201 };

    private static readonly Dictionary<int, string> Names = new()
    {
        [1] = "Raw Read Error Rate",
        [2] = "Throughput Performance",
        [3] = "Spin-Up Time",
        [4] = "Start/Stop Count",
        [5] = "Reallocated Sectors Count",
        [6] = "Read Channel Margin",
        [7] = "Seek Error Rate",
        [8] = "Seek Time Performance",
        [9] = "Power-On Hours",
        [10] = "Spin Retry Count",
        [11] = "Recalibration Retries",
        [12] = "Power Cycle Count",
        [13] = "Soft Read Error Rate",
        [22] = "Current Helium Level",
        [170] = "Available Reserved Space",
        [171] = "Program Fail Count",
        [172] = "Erase Fail Count",
        [173] = "Wear Leveling Count",
        [174] = "Unexpected Power Loss Count",
        [175] = "Program Fail Count (chip)",
        [176] = "Erase Fail Count (chip)",
        [177] = "Wear Range Delta",
        [179] = "Used Reserved Block Count",
        [180] = "Unused Reserved Block Count",
        [181] = "Program Fail Count (total)",
        [182] = "Erase Fail Count (total)",
        [183] = "SATA Downshift Error Count",
        [184] = "End-to-End Error",
        [187] = "Reported Uncorrectable Errors",
        [188] = "Command Timeout",
        [189] = "High Fly Writes",
        [190] = "Airflow Temperature",
        [191] = "G-Sense Error Rate",
        [192] = "Power-Off Retract Count",
        [193] = "Load/Unload Cycle Count",
        [194] = "Temperature",
        [195] = "Hardware ECC Recovered",
        [196] = "Reallocation Event Count",
        [197] = "Current Pending Sector Count",
        [198] = "Uncorrectable Sector Count",
        [199] = "UltraDMA CRC Error Count",
        [200] = "Multi-Zone Error Rate",
        [201] = "Soft Read Error Rate",
        [202] = "Data Address Mark Errors",
        [203] = "Run Out Cancel",
        [204] = "Soft ECC Correction",
        [205] = "Thermal Asperity Rate",
        [206] = "Flying Height",
        [207] = "Spin High Current",
        [209] = "Offline Seek Performance",
        [220] = "Disk Shift",
        [221] = "G-Sense Error Rate",
        [222] = "Loaded Hours",
        [223] = "Load/Unload Retry Count",
        [224] = "Load Friction",
        [225] = "Load/Unload Cycle Count",
        [226] = "Load-In Time",
        [227] = "Torque Amplification Count",
        [228] = "Power-Off Retract Cycle",
        [230] = "Drive Life Protection Status",
        [231] = "SSD Life Left",
        [232] = "Available Reserved Space",
        [233] = "Media Wearout Indicator",
        [234] = "Average Erase Count",
        [235] = "Good Block Count",
        [240] = "Head Flying Hours",
        [241] = "Total LBAs Written",
        [242] = "Total LBAs Read",
        [249] = "NAND Writes (1GiB)",
        [250] = "Read Error Retry Rate",
        [254] = "Free Fall Sensor"
    };

    public static string NameOf(int id) => Names.TryGetValue(id, out var n) ? n : $"Unknown attribute {id}";

    public static bool IsCritical(int id) => CriticalIds.Contains(id);

    /// <summary>Разбирает буфер атрибутов; thresholds может быть null.</summary>
    public static List<SmartAttribute> Parse(byte[] data, byte[]? thresholds)
    {
        var result = new List<SmartAttribute>();
        if (data == null || data.Length < FirstEntryOffset + EntrySize) return result;

        var limits = ParseThresholds(thresholds);
        for (int i = FirstEntryOffset, n = 0; n < MaxEntries && i + EntrySize <= data.Length; i += EntrySize, n++)
        {
            int id = data[i];
            if (id == 0) continue;                       // пустая запись
            long raw = 0;
            for (int b = 0; b < 6; b++) raw |= (long)data[i + 5 + b] << (8 * b);

            var attr = new SmartAttribute
            {
                Id = id,
                Name = NameOf(id),
                Value = data[i + 3],
                Worst = data[i + 4],
                Raw = raw,
                Critical = IsCritical(id)
            };
            if (limits.TryGetValue(id, out var th) && th > 0)
            {
                attr.Threshold = th;
                attr.Ok = attr.Value > th;
            }
            attr.RawText = RawText(id, raw);
            result.Add(attr);
        }
        return result;
    }

    public static Dictionary<int, int> ParseThresholds(byte[]? thresholds)
    {
        var map = new Dictionary<int, int>();
        if (thresholds == null || thresholds.Length < FirstEntryOffset + EntrySize) return map;
        for (int i = FirstEntryOffset, n = 0; n < MaxEntries && i + EntrySize <= thresholds.Length; i += EntrySize, n++)
        {
            int id = thresholds[i];
            if (id == 0) continue;
            map[id] = thresholds[i + 1];
        }
        return map;
    }

    /// <summary>Человекочитаемое сырое значение (у части атрибутов оно упаковано).</summary>
    public static string RawText(int id, long raw) => id switch
    {
        9 or 240 => $"{raw & 0xFFFFFFFF} ч",
        190 or 194 => $"{raw & 0xFF} °C",
        231 or 233 => $"{raw}",
        241 or 242 => $"{raw} LBA",
        _ => raw.ToString()
    };

    /// <summary>Температура из атрибутов 194/190, если есть.</summary>
    public static double? TemperatureOf(IEnumerable<SmartAttribute> attrs)
    {
        foreach (var a in attrs)
            if (a.Id is 194 or 190)
            {
                var t = a.Raw & 0xFF;
                if (t > 0 && t < 150) return t;
            }
        return null;
    }

    /// <summary>Наработка в часах (атрибут 9).</summary>
    public static double? PowerOnHoursOf(IEnumerable<SmartAttribute> attrs)
    {
        foreach (var a in attrs)
            if (a.Id == 9)
            {
                var h = a.Raw & 0xFFFFFFFF;
                if (h > 0) return h;
            }
        return null;
    }

    /// <summary>
    /// Оценка здоровья в процентах: у SSD — «остаток ресурса» (231/233/173),
    /// иначе — минимальный запас по нормализованным критическим атрибутам.
    /// </summary>
    public static double? HealthOf(IReadOnlyList<SmartAttribute> attrs)
    {
        if (attrs.Count == 0) return null;
        foreach (var id in new[] { 231, 233, 202, 173 })
        {
            var a = attrs.FirstOrDefault(x => x.Id == id);
            if (a != null && a.Value is > 0 and <= 100) return a.Value;
        }
        double? worst = null;
        foreach (var a in attrs)
        {
            if (!a.Critical || a.Threshold is not > 0) continue;
            var span = 100.0 - a.Threshold.Value;
            if (span <= 0) continue;
            var pct = Math.Clamp((a.Value - a.Threshold.Value) / span * 100.0, 0, 100);
            worst = worst == null ? pct : Math.Min(worst.Value, pct);
        }
        return worst == null ? null : Math.Round(worst.Value);
    }
}
