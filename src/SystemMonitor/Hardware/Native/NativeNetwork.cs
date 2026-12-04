using System.Diagnostics;
using System.Net.NetworkInformation;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware.Native;

/// <summary>
/// Сетевые интерфейсы: счётчики октетов из стека Windows (GetIfEntry2 под капотом
/// System.Net.NetworkInformation) + производные скорости. Работает без админа.
/// Имена и типы сенсоров СОВПАДАЮТ с тем, что отдаёт LHM для `/nic/*`
/// (Data Uploaded/Downloaded, Upload/Download Speed, Network Utilization) —
/// поэтому SnapshotBuilder разбирает локальные и удалённые вкладки одним кодом.
/// </summary>
public sealed class NativeNetwork
{
    /// Метаданные интерфейса не выражаются сенсорами — едут в HardwareDto.Meta.
    public const string MetaKind = NetworkMetaKeys.Kind;
    public const string MetaStatus = NetworkMetaKeys.Status;
    public const string MetaSpeed = NetworkMetaKeys.SpeedBps;

    private static readonly TimeSpan AdapterListTtl = TimeSpan.FromSeconds(15);

    private sealed class NicSample
    {
        public string Id = "";
        public string Name = "";
        public string Kind = "";
        public bool Up;
        public long SpeedBps;
        public long BytesSent;
        public long BytesReceived;
        public double? UploadBytesSec;
        public double? DownloadBytesSec;
    }

    private readonly CumulativeRateTracker _rates = new();
    private readonly object _gate = new();
    private NetworkInterface[] _adapters = Array.Empty<NetworkInterface>();
    private DateTime _adaptersAt = DateTime.MinValue;
    private List<NicSample> _samples = new();

    public void Update()
    {
        lock (_gate)
        {
            try { _samples = Sample(); }
            catch (Exception ex) { AppLog.Debug($"network sample failed: {ex.Message}"); }
        }
    }

    public IReadOnlyList<HardwareDto> Tree()
    {
        lock (_gate)
        {
            var list = new List<HardwareDto>(_samples.Count);
            foreach (var n in _samples) list.Add(ToDto(n));
            return list;
        }
    }

    private List<NicSample> Sample()
    {
        if (DateTime.UtcNow - _adaptersAt > AdapterListTtl)
        {
            _adapters = NetworkInterface.GetAllNetworkInterfaces();
            _adaptersAt = DateTime.UtcNow;
        }

        var now = (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
        var result = new List<NicSample>();
        foreach (var ni in _adapters)
        {
            if (!IsInteresting(ni)) continue;
            try
            {
                var stats = ni.GetIPStatistics();
                var sample = new NicSample
                {
                    Id = ni.Id,
                    Name = string.IsNullOrWhiteSpace(ni.Name) ? ni.Description : ni.Name,
                    Kind = KindOf(ni.NetworkInterfaceType),
                    Up = ni.OperationalStatus == OperationalStatus.Up,
                    SpeedBps = ni.Speed > 0 ? ni.Speed : 0,
                    BytesSent = stats.BytesSent,
                    BytesReceived = stats.BytesReceived
                };
                sample.UploadBytesSec = _rates.Rate($"net:{sample.Id}:tx", sample.BytesSent, now);
                sample.DownloadBytesSec = _rates.Rate($"net:{sample.Id}:rx", sample.BytesReceived, now);
                result.Add(sample);
            }
            catch (NetworkInformationException)
            {
                _adaptersAt = DateTime.MinValue;   // список устарел — перечитать на следующем тике
            }
            catch (PlatformNotSupportedException) { }
        }
        return result;
    }

    /// Петля и туннели шумят и не несут полезной картины — как и в LHM.
    private static bool IsInteresting(NetworkInterface ni) =>
        ni.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
        ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel;

    internal static string KindOf(NetworkInterfaceType type) => type switch
    {
        NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or
        NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx or
        NetworkInterfaceType.Ethernet3Megabit => "Ethernet",
        NetworkInterfaceType.Wireless80211 => "Wi-Fi",
        NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 => "WWAN",
        NetworkInterfaceType.Ppp => "PPP",
        _ => type.ToString()
    };

    private static HardwareDto ToDto(NicSample n)
    {
        var id = $"/nic/{n.Id}";
        var hw = new HardwareDto
        {
            Identifier = id,
            Name = n.Name,
            Type = "network",
            Meta = new Dictionary<string, string>
            {
                [MetaKind] = n.Kind,
                [MetaStatus] = n.Up ? "up" : "down",
                [MetaSpeed] = n.SpeedBps.ToString()
            }
        };
        hw.Sensors.Add(Sensor(id, "load/1", "Network Utilization", "Load", Utilization(n)));
        hw.Sensors.Add(Sensor(id, "data/2", "Data Uploaded", "Data", n.BytesSent / 1073741824.0));
        hw.Sensors.Add(Sensor(id, "data/3", "Data Downloaded", "Data", n.BytesReceived / 1073741824.0));
        hw.Sensors.Add(Sensor(id, "throughput/7", "Upload Speed", "Throughput", n.UploadBytesSec));
        hw.Sensors.Add(Sensor(id, "throughput/8", "Download Speed", "Throughput", n.DownloadBytesSec));
        return hw;
    }

    /// Загрузка канала по большей из сторон, как считает Task Manager / LHM.
    private static double? Utilization(NicSample n)
    {
        if (n.SpeedBps <= 0) return null;
        var bytesSec = Math.Max(n.UploadBytesSec ?? 0, n.DownloadBytesSec ?? 0);
        if (n.UploadBytesSec == null && n.DownloadBytesSec == null) return null;
        return Math.Round(Math.Clamp(bytesSec * 8 / n.SpeedBps * 100, 0, 100), 2);
    }

    private static SensorDto Sensor(string hwId, string suffix, string name, string type, double? value) => new()
    {
        Identifier = $"{hwId}/{suffix}",
        Parent = hwId,
        Name = name,
        Type = type,
        Value = value == null ? null : Math.Round(value.Value, 3)
    };
}
