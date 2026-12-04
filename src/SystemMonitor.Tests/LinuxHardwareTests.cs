using SystemMonitor.Hardware.Linux;
using SystemMonitor.Monitoring;
using Xunit;

namespace SystemMonitor.Tests;

public class LinuxHardwareTests
{
    private sealed class Fixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "linux-hw-" + Guid.NewGuid().ToString("N"));
        public void Put(string path, string value)
        {
            // на Windows двоеточие в имени файла недопустимо (LinuxFs подменяет его так же), на Linux оно настоящее
            var name = OperatingSystem.IsWindows() ? path.Replace(":", "__colon__", StringComparison.Ordinal) : path;
            var file = Path.Combine(Root, name.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, value);
        }
        public void Dir(string path) => Directory.CreateDirectory(Path.Combine(Root, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
        public void Dispose() { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
    }

    private sealed class FakeNvml : INvml
    {
        public bool Available => true;
        public int Count() => 1;
        public string Name(int index) => "Fake NVIDIA";
        public double? Temperature(int index) => 55;
        public (double? Core, double? Memory) Utilization(int index) => (70, 40);
        public double? Clock(int index, int domain) => domain == 0 ? 1800 : 7000;
        public double? PowerWatts(int index) => 125;
        public (ulong Used, ulong Total)? Memory(int index) => (2UL << 30, 8UL << 30);
        public double? Fan(int index) => 45;
        public void Dispose() { }
    }

    private sealed class BrokenGpu : ILinuxGpuProvider
    {
        public string Id => "gpu-broken";
        public IReadOnlyList<SystemMonitor.Hardware.HardwareDto> Read(DateTimeOffset now) => throw new InvalidOperationException("fixture failure");
    }

    private static void Seed(Fixture f)
    {
        f.Put("/proc/cpuinfo", "vendor_id : GenuineIntel\nmodel name : Fixture CPU\ncpu MHz : 2400\ncpu MHz : 1800\n");
        f.Put("/proc/stat", "cpu 100 0 100 800 0\ncpu0 50 0 50 400 0\ncpu1 50 0 50 400 0\n");
        f.Put("/sys/devices/cpu_core/cpus", "0\n"); f.Put("/sys/devices/cpu_atom/cpus", "1\n");
        f.Put("/sys/devices/system/cpu/cpu0/cpufreq/scaling_cur_freq", "3200000");
        f.Put("/sys/devices/system/cpu/cpu1/cpufreq/scaling_cur_freq", "2200000");
        f.Put("/sys/class/hwmon/hwmon0/name", "coretemp"); f.Put("/sys/class/hwmon/hwmon0/temp1_label", "Package id 0"); f.Put("/sys/class/hwmon/hwmon0/temp1_input", "52000");
        f.Put("/sys/class/hwmon/hwmon1/name", "nct6775"); f.Put("/sys/class/hwmon/hwmon1/fan1_label", "Chassis"); f.Put("/sys/class/hwmon/hwmon1/fan1_input", "1200"); f.Put("/sys/class/hwmon/hwmon1/temp1_label", "System"); f.Put("/sys/class/hwmon/hwmon1/temp1_input", "35000"); f.Put("/sys/class/hwmon/hwmon1/in1_label", "Vcore"); f.Put("/sys/class/hwmon/hwmon1/in1_input", "1100");
        f.Put("/sys/class/powercap/intel-rapl:0/energy_uj", "9000000"); f.Put("/sys/class/powercap/intel-rapl:0/max_energy_range_uj", "10000000");
        f.Put("/proc/meminfo", "MemTotal: 4194304 kB\nMemAvailable: 2097152 kB\n");
        foreach (var (name, rot, model) in new[] { ("nvme0n1", "0", "Fixture NVMe"), ("sda", "0", "Fixture SSD"), ("sdb", "1", "Fixture HDD") })
        {
            f.Put($"/sys/block/{name}/queue/rotational", rot);
            f.Put($"/sys/block/{name}/device/model", model);
        }
        f.Put("/proc/diskstats", "259 0 nvme0n1 0 0 100 0 0 0 50 0 0 100 0\n8 0 sda 0 0 200 0 0 0 100 0 0 200 0\n8 16 sdb 0 0 300 0 0 0 150 0 0 300 0\n");
        f.Put("/sys/class/hwmon/hwmon2/name", "nvme"); f.Put("/sys/class/hwmon/hwmon2/temp1_input", "39000"); f.Dir("/sys/class/hwmon/hwmon2/device/block/nvme0n1");
        f.Put("/sys/class/hwmon/hwmon3/name", "drivetemp"); f.Put("/sys/class/hwmon/hwmon3/temp1_input", "31000"); f.Dir("/sys/class/hwmon/hwmon3/device/block/sda");
        f.Put("/proc/net/dev", "Inter-| Receive | Transmit\n face |bytes packets errs drop fifo frame compressed multicast|bytes packets errs drop fifo colls carrier compressed\n eth0: 10000 0 0 0 0 0 0 0 20000 0 0 0 0 0 0 0\n veth1: 200 0 0 0 0 0 0 0 100 0 0 0 0 0 0 0\n");
        f.Put("/sys/class/net/eth0/speed", "1000"); f.Put("/sys/class/net/eth0/operstate", "up");
        f.Put("/sys/class/drm/card0/device/vendor", "0x1002"); f.Put("/sys/class/drm/card0/device/gpu_busy_percent", "65");
        f.Put("/sys/class/drm/card0/device/mem_info_vram_used", "1073741824"); f.Put("/sys/class/drm/card0/device/mem_info_vram_total", "4294967296");
        f.Put("/sys/class/drm/card0/device/hwmon/hwmon4/temp1_input", "58000"); f.Put("/sys/class/drm/card0/device/hwmon/hwmon4/temp2_input", "75000");
        f.Put("/sys/class/drm/card0/device/hwmon/hwmon4/power1_average", "90000000"); f.Put("/sys/class/drm/card0/device/hwmon/hwmon4/fan1_input", "1600");
        f.Put("/sys/class/drm/card0/device/pp_dpm_sclk", "0: 500Mhz\n1: 1600MHz *\n");
        f.Put("/sys/class/drm/card1/device/vendor", "0x8086"); f.Put("/sys/class/drm/card1/device/gt_cur_freq_mhz", "800");
        f.Put("/sys/class/drm/card1/device/hwmon/hwmon5/power1_input", "25000000");
    }

    private static void Advance(Fixture f)
    {
        f.Put("/proc/stat", "cpu 200 0 200 1600 0\ncpu0 100 0 100 800 0\ncpu1 100 0 100 800 0\n");
        f.Put("/sys/class/powercap/intel-rapl:0/energy_uj", "1000000");
        f.Put("/proc/diskstats", "259 0 nvme0n1 0 0 120 0 0 0 60 0 0 120 0\n8 0 sda 0 0 220 0 0 0 110 0 0 220 0\n8 16 sdb 0 0 320 0 0 0 160 0 0 320 0\n");
        f.Put("/proc/net/dev", "Inter-| Receive | Transmit\n face |bytes packets errs drop fifo frame compressed multicast|bytes packets errs drop fifo colls carrier compressed\n eth0: 12000 0 0 0 0 0 0 0 24000 0 0 0 0 0 0 0\n");
    }

    [Fact]
    public void LinuxHardwareBuildsDashboardFromAllModules()
    {
        using var f = new Fixture(); Seed(f);
        var now = new DateTimeOffset(2026, 10, 5, 0, 0, 0, TimeSpan.Zero);
        using var src = new LinuxHardwareSource(f.Root, [new NvmlGpuProvider(new FakeNvml()), new AmdgpuSysfsProvider(f.Root), new IntelGpuSysfsProvider(f.Root)], () => now);
        src.Update();
        var first = src.EnumerateTree();
        Assert.DoesNotContain(first.SelectMany(x => x.Sensors), s => s.Type == "Throughput" || s.Type == "Power" && s.Parent == "/intelcpu/0");
        Advance(f); now = now.AddSeconds(2); src.Update();
        var tree = src.EnumerateTree();
        Assert.Equal(10, tree.Count);
        Assert.DoesNotContain(tree, h => h.Identifier.Contains("veth"));
        Assert.All(src.Modules, m => Assert.Equal("active", m.Status));
        var snap = new SnapshotBuilder().Build(tree, "linux", false, now.ToUnixTimeSeconds());
        Assert.Equal(20, snap.Cpu.Load);
        Assert.Equal(52, snap.Cpu.Temperature);
        Assert.Equal(1, snap.Cpu.Power);
        Assert.Equal(2700, snap.Cpu.Clock);
        Assert.Equal(2, snap.Cpu.Threads);
        Assert.Equal(1, snap.Cpu.PCount);
        Assert.Equal(1, snap.Cpu.ECount);
        Assert.Equal(2, snap.Cpu.PerCore.Count);
        Assert.Equal(50, snap.Memory.Load);
        Assert.Equal(2, snap.Memory.UsedGb);
        Assert.Equal(new[] { "HDD", "NVMe", "SSD" }, snap.Storage.Select(s => s.Media).OrderBy(s => s).ToArray());
        Assert.All(snap.Storage, s => Assert.Equal(5120, s.ReadRateBytesSec));
        Assert.Equal(1000, Assert.Single(snap.Network).DownloadBytesSec);
        Assert.Equal("Ethernet", Assert.Single(snap.Network).Kind);
        Assert.Equal(1200, Assert.Single(snap.Fans.Where(x => x.Name == "Chassis")).Rpm);
        Assert.Equal(3, snap.Gpus.Count);
        Assert.Equal(125, snap.Gpus.Single(g => g.Vendor == "NVIDIA").Power);
        Assert.Equal(75, snap.Gpus.Single(g => g.Vendor == "AMD").Hotspot);
        Assert.Equal(800, snap.Gpus.Single(g => g.Vendor == "Intel").CoreClock);
        tree[0].Sensors.Clear();
        Assert.NotEmpty(src.EnumerateTree()[0].Sensors);
    }

    [Fact]
    public void EmptyAndMalformedSysrootDoNotCrash()
    {
        using var f = new Fixture(); f.Put("/proc/stat", "cpu junk\n"); f.Put("/proc/meminfo", "MemTotal: nope\n");
        using var src = new LinuxHardwareSource(f.Root, []);
        src.Update();
        Assert.Empty(src.EnumerateTree());
        Assert.DoesNotContain(src.Modules, m => m.Status == "failed");
    }

    [Fact]
    public void FailedGpuDoesNotHideOtherModulesAndVirtualNetworkIsOptIn()
    {
        using var f = new Fixture(); Seed(f);
        using var src = new LinuxHardwareSource(f.Root, [new BrokenGpu()]) { IncludeVirtualInterfaces = true };
        src.Update();
        Assert.Contains(src.Modules, m => m.Id == "gpu-broken" && m.Status == "failed" && m.Detail.Contains("fixture failure"));
        Assert.Contains(src.EnumerateTree(), h => h.Identifier == "/ram");
        Assert.Contains(src.EnumerateTree(), h => h.Identifier == "/nic/veth1");
    }

    [Fact]
    public void AmdCpuTemperatureAndIntelGpuEnergyUseExistingFiles()
    {
        using var f = new Fixture();
        f.Put("/proc/cpuinfo", "vendor_id : AuthenticAMD\nmodel name : Fixture Ryzen\ncpu MHz : 3600\n");
        f.Put("/proc/stat", "cpu 10 0 10 80\ncpu0 10 0 10 80\n");
        f.Put("/sys/class/hwmon/hwmon0/name", "k10temp");
        f.Put("/sys/class/hwmon/hwmon0/temp1_label", "Tctl");
        f.Put("/sys/class/hwmon/hwmon0/temp1_input", "61000");
        f.Put("/sys/class/hwmon/hwmon0/in0_input", "1150");
        f.Put("/sys/class/drm/card0/device/vendor", "0x8086");
        f.Put("/sys/class/drm/card0/device/hwmon/hwmon0/energy1_input", "1000000");
        var now = new DateTimeOffset(2026, 10, 5, 0, 0, 0, TimeSpan.Zero);
        using var src = new LinuxHardwareSource(f.Root, [new IntelGpuSysfsProvider(f.Root)], () => now);
        src.Update();
        var cpu = Assert.Single(src.EnumerateTree(), h => h.Type == "cpu");
        Assert.Equal("/amdcpu/0", cpu.Identifier);
        Assert.Contains(cpu.Sensors, s => s.Name == "CPU Package" && s.Value == 61);
        Assert.Contains(cpu.Sensors, s => s.Type == "Voltage" && s.Value == 1.15);
        Assert.DoesNotContain(src.EnumerateTree().SelectMany(h => h.Sensors), s => s.Type == "Power");
        f.Put("/sys/class/drm/card0/device/hwmon/hwmon0/energy1_input", "5000000");
        now = now.AddSeconds(2); src.Update();
        var gpu = Assert.Single(src.EnumerateTree(), h => h.Type == "gpu-intel");
        Assert.Contains(gpu.Sensors, s => s.Type == "Power" && s.Value == 2);
    }
}
