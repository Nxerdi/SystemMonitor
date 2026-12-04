using SystemMonitor.Hardware;
using SystemMonitor.Hardware.Native;
using SystemMonitor.Monitoring;
using Xunit;

namespace SystemMonitor.Tests;

/// Аудит универсальности: незнакомое железо, незнакомые типы сенсоров и
/// полностью пустое дерево не должны ронять сборку снапшота — только N/A.
public class ResilienceTests
{
    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    [Fact]
    public void UnknownHardwareType_DoesNotBreakSnapshot_AndStaysInDebugTree()
    {
        var exotic = new HardwareDto { Identifier = "/unknown/0", Name = "Flux Capacitor", Type = "flux-capacitor" };
        exotic.Sensors.Add(new SensorDto { Identifier = "/unknown/0/flux/0", Parent = "/unknown/0", Name = "Flux", Type = "Flux", Value = 1.21 });

        var tree = new List<HardwareDto> { exotic };
        var snap = new SnapshotBuilder().Build(tree, "test", false, Now);

        Assert.NotNull(snap.Cpu);
        Assert.Empty(snap.Gpus);
        Assert.Empty(snap.Storage);
        Assert.Empty(snap.Fans);
        Assert.Null(snap.Cpu!.Temperature);

        var flat = TreeScanner.Scan(tree);
        Assert.Contains(flat, s => s.Type == "Flux");                 // сенсор виден
        Assert.NotNull(TreeScanner.ToDebugTree(tree));                // и дерево строится
        Assert.Equal("", Units.ForSensorType("Flux"));                // неизвестная единица — пусто, не исключение
    }

    [Fact]
    public void EmptyTree_ProducesEmptySnapshotWithoutThrowing()
    {
        var snap = new SnapshotBuilder().Build(Array.Empty<HardwareDto>(), "empty", false, Now);
        Assert.NotNull(snap.Cpu);
        Assert.Null(snap.Cpu!.Load);
        Assert.Null(snap.Memory!.TotalGb);   // remote-вкладка не подставляет память ЭТОЙ машины
        Assert.Empty(snap.Storage);
        Assert.Empty(snap.Gpus);
        Assert.Null(snap.Gpu);
    }

    [Fact]
    public void LocalBuilder_FallsBackToNativeMemory_WhenTreeHasNoMemoryNode()
    {
        var snap = new SnapshotBuilder(local: true).Build(Array.Empty<HardwareDto>(), "local", false, Now);
        Assert.NotNull(snap.Memory);
        Assert.True(snap.Memory!.TotalGb is > 0, "локальная вкладка должна брать RAM из GlobalMemoryStatusEx");
    }

    [Fact]
    public void SensorsWithoutValues_DegradeToNulls()
    {
        var cpu = new HardwareDto { Identifier = "/cpu/0", Name = "CPU", Type = "cpu" };
        cpu.Sensors.Add(new SensorDto { Identifier = "/cpu/0/temperature/0", Parent = "/cpu/0", Name = "CPU Package", Type = "Temperature", Value = null });
        cpu.Sensors.Add(new SensorDto { Identifier = "/cpu/0/load/0", Parent = "/cpu/0", Name = "CPU Total", Type = "Load", Value = null });
        var disk = new HardwareDto { Identifier = "/nvme/0", Name = "Some Drive", Type = "storage" };
        disk.Sensors.Add(new SensorDto { Identifier = "/nvme/0/temperature/0", Parent = "/nvme/0", Name = "Temperature", Type = "Temperature", Value = null });

        var snap = new SnapshotBuilder().Build(new List<HardwareDto> { cpu, disk }, "novalues", false, Now);

        Assert.Null(snap.Cpu!.Temperature);
        Assert.Null(snap.Cpu.Load);
        var d = Assert.Single(snap.Storage);
        Assert.Null(d.Temperature);
        Assert.Null(d.HealthPct);
        Assert.Equal("NVMe", d.Media);   // тип носителя по схеме идентификатора, не по имени модели
    }

    [Fact]
    public void MockSource_ContainsUnknownDeviceAndStillBuilds()
    {
        using var mock = new MockHardwareSource();
        mock.Update();
        var tree = mock.EnumerateTree();

        Assert.Contains(tree, h => h.Type == "flux-capacitor");
        var snap = new SnapshotBuilder().Build(tree, "mock", false, Now);
        Assert.NotNull(snap.Cpu!.Load);
        Assert.Equal(2, snap.Gpus.Count);
        Assert.Equal(2, snap.Storage.Count);   // экзотика не попала в диски
    }

    [Theory]
    [InlineData("-native-pd-1", 1)]
    [InlineData("/nvme/3", 3)]
    [InlineData("-hdd-0", 0)]
    [InlineData("/lpc/0", null)]
    public void StorageIds_ParsesDriveIndex(string id, int? expected)
        => Assert.Equal(expected, StorageIds.DriveIndexOf(id));

    [Theory]
    [InlineData(3, 11, 4294967295L, "HDD")]    // SATA HDD, скорость шпинделя «неизвестна»
    [InlineData(4, 17, 0L, "NVMe")]            // BusType 17 важнее MediaType
    [InlineData(4, 11, 0L, "SSD")]
    [InlineData(5, 11, 0L, "SCM")]
    [InlineData(0, 11, 7200L, "HDD")]          // тип не сообщён — судим по шпинделю
    [InlineData(0, 11, null, null)]            // ничего не известно — пусть решают эвристики
    public void StorageMedia_ClassifiesWithoutModelNames(int? mediaType, int? busType, long? spindle, string? expected)
        => Assert.Equal(expected, StorageMedia.Classify(mediaType, busType, spindle));
}
