using SystemMonitor.Hardware;
using SystemMonitor.Monitoring;
using Xunit;

namespace SystemMonitor.Tests;

/// <summary>
/// Контракт между Linux-агентом (`agent/linux/sm-agent.py`) и нашим разбором.
///
/// Агент не отдаёт «данные о железе вообще» — он отдаёт ровно те имена
/// и единицы, которые ищет SnapshotBuilder. Стоит переименовать датчик или
/// отдать килобайты вместо байт, и метрика молча станет N/A или уедет
/// в тысячу раз: ни ошибки, ни строки в логе. Ровно так мы уже теряли
/// видеокарту AMD, SATA-диск и половину ядер на чужой машине.
///
/// Фикстура — снимок того, что агент выдаёт на машине с четырьмя ядрами,
/// одним NVMe, одним интерфейсом и парой вентиляторов. Тест проверяет
/// НАШУ сторону: что такое дерево превращается в осмысленный снапшот.
/// Сам python-скрипт проверяется только запуском на живой машине.
/// </summary>
public class LinuxAgentContractTests
{
    private static SystemMonitor.Models.SystemSnapshot Snapshot()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "linux-agent.json");
        var tree = new RemoteLhmSource("linux", "http://127.0.0.1:8085").Parse(File.ReadAllText(path));
        return new SnapshotBuilder().Build(tree, "linux-test", elevated: false, timestampSec: 1000);
    }

    [Fact]
    public void Cpu_LoadClocksAndPackageTemperature()
    {
        var cpu = Snapshot().Cpu;

        Assert.NotNull(cpu);
        Assert.Equal("Intel(R) Xeon(R) CPU E5-2670 0 @ 2.60GHz", cpu!.Name);
        Assert.Equal(7.5, cpu.Load);            // «CPU Total», а не среднее по ядрам
        Assert.Equal(41, cpu.Temperature);      // «CPU Package»
        Assert.Equal(4, cpu.PerCore.Count);
        Assert.Equal(new[] { "Core #1", "Core #2", "Core #3", "Core #4" },
                     cpu.PerCore.Select(c => c.Name));
        Assert.Equal(2600, cpu.PerCore[0].Clock);
        Assert.Equal(12, cpu.PerCore[0].Load);
        // на Linux нет деления на P/E — виджет не должен его выдумывать
        Assert.Null(cpu.PCoreLoad);
        Assert.Null(cpu.ECoreLoad);
    }

    [Fact]
    public void Memory_TotalDerivedFromUsedAndAvailable()
    {
        var mem = Snapshot().Memory;

        Assert.NotNull(mem);
        Assert.Equal(37.5, mem!.Load);
        Assert.Equal(3, mem.UsedGb);
        Assert.Equal(5, mem.AvailableGb);
        Assert.NotNull(mem.TotalGb);
        Assert.Equal(8, mem.TotalGb!.Value, 1);
    }

    [Fact]
    public void Disk_RatesAreBytesPerSecond_NotKilobytes()
    {
        // главная ловушка единиц: Throughput бэкенд кладёт в *_bytes_sec как есть,
        // поэтому агент обязан отдавать байты в секунду
        var disk = Assert.Single(Snapshot().Storage);

        Assert.Equal("Samsung SSD 970 EVO 500GB", disk.Model);
        Assert.Equal("NVMe", disk.Media);       // тип берётся из "/nvme/0"
        Assert.Equal(38, disk.Temperature);
        Assert.Equal(1024 * 1024, disk.ReadRateBytesSec);
        Assert.Equal(512 * 1024, disk.WriteRateBytesSec);
        Assert.Equal(4.2, disk.ActivityPct);    // «Total Activity» из io_ticks
        Assert.Null(disk.HealthPct);            // SMART агент не читает
    }

    [Fact]
    public void Network_SpeedsTotalsAndUtilization()
    {
        var nic = Assert.Single(Snapshot().Network);

        Assert.Equal("eth0", nic.Name);
        Assert.Equal(125000, nic.DownloadBytesSec);
        Assert.Equal(62500, nic.UploadBytesSec);
        Assert.Equal(12.5, nic.DownloadedGb);
        Assert.Equal(3.25, nic.UploadedGb);
        Assert.Equal(0.1, nic.UtilizationPct);
    }

    [Fact]
    public void Fans_CollectedFromHwmonChip()
    {
        // у агента чип hwmon становится корневым узлом "/lpc/<чип>/N";
        // без типа superio вентиляторы не собрались бы вообще
        var fans = Snapshot().Fans;

        Assert.Equal(2, fans.Count);
        Assert.Contains(fans, f => f.Rpm == 1240);
    }
}
