using SystemMonitor.Hardware;
using SystemMonitor.Monitoring;
using Xunit;

namespace SystemMonitor.Tests;

/// <summary>
/// Разбор настоящего /data.json удалённого LibreHardwareMonitor 0.9.6:
/// ASUS B760M + i5-12400F + RX 6600 + три накопителя, русская Windows.
///
/// Синтетические деревья таких вещей не ловят — именно на этой машине
/// выяснилось, что видеокарта приходит как «/gpu-amd/0» (мы знали только
/// старое «/gpu-ati»), а SATA-накопитель как «/ssd/0» (знали «/hdd» и «/nvme»).
/// Оба раза железо молча пропадало из дашборда.
///
/// В фикстуре заменены имя компьютера и GUID сетевых адаптеров, всё остальное
/// как пришло по сети, включая русские названия адаптеров и запятую в числах.
/// </summary>
public class RemoteFixtureTests
{
    private static SystemMonitor.Models.SystemSnapshot Snapshot()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "remote-lhm-rx6600.json");
        var tree = new RemoteLhmSource("test", "http://127.0.0.1:8085").Parse(File.ReadAllText(path));
        return new SnapshotBuilder().Build(tree, "remote-test", elevated: false, timestampSec: 1000);
    }

    [Fact]
    public void AmdCard_IsRecognizedWithVendorAndMetrics()
    {
        var g = Snapshot().Gpu;

        Assert.NotNull(g);
        Assert.Equal("AMD Radeon RX 6600", g!.Name);
        Assert.Equal("AMD", g.Vendor);
        Assert.True(g.Discrete);
        Assert.Equal(49, g.Temperature);
        Assert.Equal(49, g.Hotspot);
        Assert.Equal(1740, g.MemoryClock);
        Assert.Equal(15, g.Power);            // «GPU Package», а не «Package» как у NVIDIA
        Assert.Equal(0, g.FanRpm);            // карта в простое, вентиляторы стоят
        Assert.Equal(7.98, g.MemoryTotalGb!.Value, 2);
    }

    [Fact]
    public void SataSsd_IsNotLost()
    {
        var storage = Snapshot().Storage;

        Assert.Equal(3, storage.Count);       // два NVMe и один SATA
        var sata = Assert.Single(storage, d => d.Model == "TEAM T2532TB");
        Assert.Equal(16, sata.Temperature);
        Assert.Equal(90, sata.HealthPct);
        // тип носителя у remote берётся из идентификатора: по «TEAM T2532TB» не угадать
        Assert.Equal("SSD", sata.Media);
        Assert.All(storage.Where(d => d.Model != "TEAM T2532TB"), d => Assert.Equal("NVMe", d.Media));
    }

    [Fact]
    public void PerCore_MergesThreadsIntoCores()
    {
        // LHM отдаёт «CPU Core #3 Thread #2»: если брать последнее число в имени,
        // шесть ядер 12400F схлопываются в два «ядра» с номерами потоков
        var cpu = Snapshot().Cpu!;

        Assert.Equal(6, cpu.PerCore.Count);
        Assert.Equal(12, cpu.Threads);
        Assert.Equal(
            new[] { "Core #1", "Core #2", "Core #3", "Core #4", "Core #5", "Core #6" },
            cpu.PerCore.Select(c => c.Name));
        Assert.All(cpu.PerCore, c => Assert.NotNull(c.Clock));
    }

    [Fact]
    public void Cpu_PackageValuesPickedFromLocalizedTree()
    {
        var cpu = Snapshot().Cpu;

        Assert.NotNull(cpu);
        Assert.Equal("12th Gen Intel Core i5-12400F", cpu!.Name);
        Assert.Equal(1.9, cpu.Load);
        Assert.Equal(28, cpu.Temperature);    // «CPU Package», не «Core Max»
        Assert.Equal(6.8, cpu.Power);
        // 12400F не гибридный: P/E-разбивки быть не должно
        Assert.Null(cpu.PCoreLoad);
        Assert.Null(cpu.ECoreLoad);
    }

    [Fact]
    public void MemoryComesFromRam_NotVram()
    {
        // у LHM «/ram» и «/vram» устроены одинаково («Memory Used»/«Memory Available»),
        // перепутать их — показать вместо оперативной памяти видеопамять
        var mem = Snapshot().Memory;

        Assert.NotNull(mem);
        Assert.Equal(33.3, mem!.Load);
        Assert.Equal(5.3, mem.UsedGb);
        Assert.Equal(10.5, mem.AvailableGb);
    }

    [Fact]
    public void NetworkInterfaces_SurviveLocalizedNames()
    {
        var nics = Snapshot().Network;

        Assert.Equal(5, nics.Count);
        Assert.Contains(nics, n => n.Name == "Ethernet");
        Assert.Contains(nics, n => n.Name.Contains("Bluetooth"));
    }
}
