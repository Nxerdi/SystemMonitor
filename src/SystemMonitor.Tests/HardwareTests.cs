using SystemMonitor.Hardware;
using SystemMonitor.Monitoring;
using SystemMonitor.Tests.Fixtures;
using Xunit;

namespace SystemMonitor.Tests;

public class GpuDetectionTests
{
    private static SystemMonitor.Models.SystemSnapshot Build(params HardwareDto[] hardwares)
    {
        return new SnapshotBuilder().Build(hardwares, "test", false, 1000);
    }

    [Fact]
    public void Gpu_AllMetricsDetected()
    {
        var gpu = TreeFactory.GpuNvidia(sensors: new[]
        {
            TreeFactory.S("/gpu/0/temperature/0", "GPU Core", "Temperature", 56),
            TreeFactory.S("/gpu/0/temperature/1", "GPU Hot Spot", "Temperature", 67.5),
            TreeFactory.S("/gpu/0/load/0", "GPU Core", "Load", 100),
            TreeFactory.S("/gpu/0/load/1", "GPU Memory", "Load", 42),
            TreeFactory.S("/gpu/0/clock/0", "GPU Core", "Clock", 1965),
            TreeFactory.S("/gpu/0/clock/1", "GPU Memory", "Clock", 9501),
            TreeFactory.S("/gpu/0/smalldata/0", "GPU Memory Used", "SmallData", 8192),
            TreeFactory.S("/gpu/0/smalldata/1", "GPU Memory Total", "SmallData", 16384),
            TreeFactory.S("/gpu/0/power/0", "Package", "Power", 250.5)
        });

        var snap = Build(gpu);
        var g = snap.Gpu!;
        Assert.Equal("NVIDIA", g.Vendor);
        Assert.True(g.Discrete);
        Assert.Equal(56, g.Temperature);
        Assert.Equal(67.5, g.Hotspot);
        Assert.Equal(100, g.Load);
        Assert.Equal(42, g.MemoryLoad);
        Assert.Equal(1965, g.CoreClock);
        Assert.Equal(9501, g.MemoryClock);
        Assert.Equal(8, g.MemoryUsedGb);
        Assert.Equal(16, g.MemoryTotalGb);
        Assert.Equal(250.5, g.Power);
    }

    [Fact]
    public void DiscreteGpu_PreferredOverIntegrated()
    {
        var igpu = TreeFactory.GpuNvidia(id: "/gpu/5", name: "Iris Xe", type: "gpu-intel", sensors: new[]
        {
            TreeFactory.S("/gpu/5/temperature/0", "GPU Core", "Temperature", 41)
        });

        var dgpu = TreeFactory.GpuNvidia(id: "/gpu/0", name: "RTX Test", sensors: new[]
        {
            TreeFactory.S("/gpu/0/temperature/0", "GPU Core", "Temperature", 55)
        });

        var snap = Build(igpu, dgpu);
        Assert.Equal(2, snap.Gpus.Count);
        Assert.True(snap.Gpu!.Discrete);
        Assert.Equal(55, snap.Gpu.Temperature);
    }

    [Fact]
    public void MissingHotspot_DoesNotBreakOtherMetrics()
    {
        var gpu = TreeFactory.GpuNvidia(sensors: new[]
        {
            TreeFactory.S("/gpu/0/temperature/0", "GPU Core", "Temperature", 50),
            TreeFactory.S("/gpu/0/load/0", "GPU Core", "Load", 30)
        });
        var snap = Build(gpu);
        var g = snap.Gpu!;
        Assert.Null(g.Hotspot);
        Assert.Equal(50, g.Temperature);
        Assert.Equal(30, g.Load);
        Assert.Null(g.MemoryClock);
        Assert.Null(g.Power);
    }
}

public class StorageDetectionTests
{
    private readonly SnapshotBuilder _builder = new();

    private SystemMonitor.Models.StorageSnapshot BuildOne(
        (string type, string name, double? value)[] sensors,
        long ts = 1000,
        string id = "/hdd/0",
        string model = "Samsung SSD 980 PRO 1TB")
    {
        var st = TreeFactory.Storage(id, model, sensors);
        return _builder.Build(new[] { st }, "test", false, ts).Storage.Single();
    }

    [Fact]
    public void Storage_TemperatureHealthActivity_Detected()
    {
        var st = BuildOne(new (string type, string name, double? value)[]
        {
            ("Temperature", "Temperature", 47.0),
            ("Load", "Remaining Life", 96.0),
            ("Load", "Read Activity", 25.0),
            ("Load", "Write Activity", 12.0)
        });

        Assert.Equal("SSD", st.Media);
        Assert.Equal(47, st.Temperature);
        Assert.Equal(96, st.HealthPct);
        Assert.Equal(25, st.ReadActivityPct);
        Assert.Equal(12, st.WriteActivityPct);
        Assert.Equal(25, st.ActivityPct);
    }

    [Fact]
    public void Storage_RatesDerivedFromCumulativeGB()
    {
        var s1 = BuildOne(new (string type, string name, double? value)[] { ("Data", "Data Read", 1200.0) }, ts: 1000);

        // second tick 60s later with +60 GB written to the counter => 1 GB/s
        var s2 = BuildOne(new (string type, string name, double? value)[] { ("Data", "Data Read", 1260.0) }, ts: 1060);

        Assert.Null(s1.ReadRateBytesSec);
        Assert.NotNull(s2.ReadRateBytesSec);
        Assert.InRange(s2.ReadRateBytesSec!.Value, 1e9 * 0.99, 1e9 * 1.01);
    }

    [Fact]
    public void Storage_CounterReset_ProducesNoSpike()
    {
        _ = BuildOne(new (string type, string name, double? value)[] { ("Data", "Data Read", 5000.0) }, ts: 1000);
        var afterReset = BuildOne(new (string type, string name, double? value)[] { ("Data", "Data Read", 3.0) }, ts: 1060);
        if (afterReset.ReadRateBytesSec != null)
            Assert.InRange(afterReset.ReadRateBytesSec.Value, 0, 1e6);
    }

    [Fact]
    public void Storage_MissingEverything_ReturnsNulls()
    {
        var st = BuildOne(Array.Empty<(string, string, double?)>(), model: "Generic Disk");
        Assert.Null(st.Temperature);
        Assert.Null(st.HealthPct);
        Assert.Null(st.ActivityPct);
        Assert.Null(st.ReadRateBytesSec);
    }

    [Theory]
    [InlineData("Samsung SSD 980 PRO 1TB", "SSD")]
    [InlineData("WDC WD40EFRX", "HDD")]
    [InlineData("Crucial P3 Plus NVMe", "NVMe")]
    [InlineData("WDC WDS120G2G0A-", "SSD")]
    public void MediaClassification(string model, string expected)
    {
        Assert.Equal(expected, SnapshotBuilder.ClassifyMedia(model));
    }
}

public class MemoryAndFanTests
{
    [Fact]
    public void Memory_UsedAvailableSummed()
    {
        var mem = TreeFactory.Memory(("Memory", 61.5), ("Used", 21.3), ("Available", 10.7));
        var snap = new SnapshotBuilder().Build(new[] { mem }, "test", false, 1000).Memory!;

        Assert.Equal(61.5, snap.Load);
        Assert.Equal(21.3, snap.UsedGb);
        Assert.Equal(10.7, snap.AvailableGb);
        Assert.NotNull(snap.TotalGb);
        Assert.Equal(32, snap.TotalGb!.Value, 1);
    }

    [Fact]
    public void Fans_CollectedFromSubhardware_AndDeduped()
    {
        var mb = TreeFactory.MotherboardWithSuperIo(
            fans: new[] { ("CPU Fan", (double?)940), ("Case Fan", 700) },
            temps: Array.Empty<(string, double?)>());
        var snap = new SnapshotBuilder().Build(new[] { mb }, "test", false, 1000);

        Assert.Equal(2, snap.Fans.Count);
        Assert.Contains(snap.Fans, f => f.Name == "CPU Fan" && f.Rpm == 940);
    }
}



/// <summary>
/// Тип видеокарты приходит из двух независимых мест — имени члена enum
/// (локальный LHM) и идентификатора в /data.json (remote). Оба когда-то знали
/// только «GpuAti»/«/gpu-ati», а LHM 0.9.6 отдаёт «GpuAmd»/«/gpu-amd»:
/// локально карта AMD исчезала из снапшота целиком (SnapshotBuilder отбирает
/// железо по префиксу «gpu-», а получалось «gpuamd»), у remote — теряла вендора.
/// </summary>
public class GpuVendorMappingTests
{
    [Theory]
    [InlineData("GpuAmd", "gpu-amd")]
    [InlineData("GpuAti", "gpu-amd")]      // LHM до 0.9.6 и OpenHardwareMonitor
    [InlineData("GpuNvidia", "gpu-nvidia")]
    [InlineData("GpuIntel", "gpu-intel")]
    public void LocalHardwareTypeMapsToVendor(string lhmType, string expected)
    {
        Assert.Equal(expected, LibreHardwareSource.MapType(lhmType));
    }

    [Theory]
    [InlineData("/gpu-amd/0", "gpu-amd")]
    [InlineData("/gpu-ati/0", "gpu-amd")]
    [InlineData("/gpu-nvidia/0", "gpu-nvidia")]
    [InlineData("/gpu-intel/0", "gpu-intel")]
    public void RemoteIdentifierMapsToVendor(string hwId, string expected)
    {
        Assert.Equal(expected, RemoteLhmSource.MapHardwareId(hwId));
    }

    [Fact]
    public void AnyGpuTypeKeepsPrefix_SoSnapshotBuilderSeesIt()
    {
        // страховка от следующего переименования: SnapshotBuilder ищет "gpu-"
        Assert.StartsWith("gpu-", LibreHardwareSource.MapType("GpuSomethingNew"));
    }

    [Fact]
    public void AmdCard_FullyBuilt_NotDropped()
    {
        var gpu = TreeFactory.GpuNvidia(
            id: "/gpu-amd/0",
            name: "AMD Radeon RX 6600",
            type: LibreHardwareSource.MapType("GpuAmd"),
            sensors: new[]
            {
                TreeFactory.S("/gpu-amd/0/temperature/0", "GPU Core", "Temperature", 61),
                TreeFactory.S("/gpu-amd/0/temperature/1", "GPU Hot Spot", "Temperature", 78),
                TreeFactory.S("/gpu-amd/0/load/0", "GPU Core", "Load", 84),
                TreeFactory.S("/gpu-amd/0/clock/0", "GPU Core", "Clock", 2491),
                TreeFactory.S("/gpu-amd/0/power/0", "GPU Package", "Power", 132.5),
                TreeFactory.S("/gpu-amd/0/fan/0", "GPU Fan", "Fan", 1450)
            });

        var snap = new SnapshotBuilder().Build(new[] { gpu }, "test", false, 1000);

        var g = snap.Gpu;
        Assert.NotNull(g);
        Assert.Equal("AMD Radeon RX 6600", g!.Name);
        Assert.Equal("AMD", g.Vendor);
        Assert.True(g.Discrete);
        Assert.Equal(61, g.Temperature);
        Assert.Equal(78, g.Hotspot);
        Assert.Equal(84, g.Load);
        Assert.Equal(2491, g.CoreClock);
        Assert.Equal(132.5, g.Power);
        Assert.Equal(1450, g.FanRpm);
    }
}
