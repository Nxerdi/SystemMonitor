using System.Buffers.Binary;
using SystemMonitor.Hardware.Native.Pawn.Storage;
using Xunit;

namespace SystemMonitor.Tests;

public sealed class PawnStorageTests
{
    private static readonly StorageSpace NvmeSpace = new(132_005_874_633, 500_107_849_121);
    private static readonly StorageSpace HddSpace = new(784_106_933_593, 1_000_204_895_019);

    private static byte[] NvmeLog()
    {
        var bytes = new byte[512];
        Word(bytes, 1, 325);
        bytes[3] = 100; bytes[4] = 10; bytes[5] = 6;
        Count(bytes, 32, 112_750_000);
        Count(bytes, 48, 86_333_984);
        Count(bytes, 112, 1394);
        Count(bytes, 128, 11270);
        Word(bytes, 200, 325);
        Word(bytes, 202, 326);
        return bytes;
    }

    private static byte[] NvmeIdentify()
    {
        var bytes = new byte[4096];
        Word(bytes, 266, 358); // реальное WCTEMP Samsung 970 EVO Plus: 358 K, LHM показывает 84
        Word(bytes, 268, 358);
        return bytes;
    }

    private static byte[] AtaSmart()
    {
        var bytes = new byte[512];
        Attribute(bytes, 0, 0xC2, 100, 34);
        Attribute(bytes, 1, 0x09, 99, 12291);
        Attribute(bytes, 2, 0x0C, 99, 344);
        return bytes;
    }

    private static void Word(byte[] bytes, int at, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at), value);
    private static void Count(byte[] bytes, int at, ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(at), value);
    private static void Attribute(byte[] bytes, int index, byte id, byte current, ulong raw)
    {
        int at = 2 + index * 12;
        bytes[at] = id;
        bytes[at + 3] = current;
        for (int i = 0; i < 6; i++) bytes[at + 5 + i] = (byte)(raw >> (8 * i));
    }

    [Fact]
    public void NvmeLogHasDocumentedTemperaturesCountersAndSpace()
    {
        var node = StorageDecoder.Decode(new(1, "Samsung SSD 970 EVO Plus 500GB", true, NvmeSpace.TotalBytes),
            NvmeLog(), NvmeIdentify(), null, NvmeSpace)!;
        Assert.Equal("/nvme/1", node.Identifier);
        Assert.Equal("storage", node.Type);
        Assert.Equal("Samsung SSD 970 EVO Plus 500GB", node.Name);
        Assert.Equal(52, Value(node, "/temperature/0"));
        Assert.Equal(51.85, Value(node, "/temperature/1"), 5);
        Assert.Equal(52.85, Value(node, "/temperature/2"), 5);
        Assert.Equal(84, Value(node, "/temperature/10"));
        Assert.Equal(94, Value(node, "/level/20"));
        // единица NVMe — 512000 байт; LHM показывает в ГиБ (проверено вживую: 57735 у LHM и 61993 ГБ у десятичного счёта)
        Assert.Equal(112_750_000d * 512000 / 1_073_741_824d, Value(node, "/data/21"), 1);
        Assert.Equal(1394, Value(node, "/factor/23"));
        Assert.Equal(11270, Value(node, "/factor/24"));
        Assert.Equal(100, Value(node, "/level/100"));
        Assert.Equal(10, Value(node, "/level/101"));
        Assert.Equal(6, Value(node, "/level/102"));
        Assert.InRange(Value(node, "/load/30"), 73.5, 73.7);
        Assert.InRange(Value(node, "/data/31"), 132, 132.1);
        Assert.InRange(Value(node, "/data/32"), 500, 500.2);
    }

    [Fact]
    public void AtaAttributesHaveTemperatureHoursCyclesWithoutUnverifiedLife()
    {
        var node = StorageDecoder.Decode(new(0, "HGST HTE721010A9E630", false, HddSpace.TotalBytes),
            AtaSmart(), null, new byte[512], HddSpace)!;
        Assert.Equal(34, Value(node, "/temperature/0"));
        Assert.Equal(344, Value(node, "/factor/23"));
        Assert.Equal(12291, Value(node, "/factor/24"));
        Assert.DoesNotContain(node.Sensors, s => s.Name == "Life");
        Assert.InRange(Value(node, "/load/30"), 21.5, 21.7);
    }

    [Fact]
    public void IdentifiersNamesAndTypesMatchGoldenExceptPdhActivity()
    {
        var nodes = new[]
        {
            StorageDecoder.Decode(new(1, "Samsung SSD 970 EVO Plus 500GB", true, NvmeSpace.TotalBytes), NvmeLog(), NvmeIdentify(), null, NvmeSpace)!,
            StorageDecoder.Decode(new(0, "HGST HTE721010A9E630", false, HddSpace.TotalBytes), AtaSmart(), null, null, HddSpace)!
        };
        var actual = nodes.SelectMany(n => n.Sensors).ToDictionary(s => s.Identifier);
        string fixture = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Fixtures", "golden-storage.tsv"));
        var expected = File.ReadAllLines(fixture)
            .Select(line => line.Split('\t'))
            .Where(parts => parts.Length >= 3 && !parts[0].StartsWith("/native/") &&
                !parts[0].Contains("/load/5") && !parts[0].Contains("/throughput/"))
            .ToArray();
        Assert.Equal(expected.Length, actual.Count);
        foreach (var row in expected)
        {
            Assert.True(actual.TryGetValue(row[0], out var sensor), row[0]);
            Assert.Equal(row[1], sensor.Type);
            Assert.Equal(row[2], sensor.Name);
        }
    }

    [Fact]
    public void FailedDevicesAreSkippedAndOpenFailsWhenNoneReadable()
    {
        using var failed = new StorageModule(new FakeIo(false));
        Assert.False(failed.TryOpen());
        Assert.Empty(failed.Snapshot());
        using var partial = new StorageModule(new FakeIo(true));
        Assert.True(partial.TryOpen());
        Assert.Single(partial.Snapshot());
        Assert.Equal("/nvme/1", partial.Snapshot()[0].Identifier);
    }

    [Fact]
    public void EmptyOrShortSmartResponsesAreRejected()
    {
        var info = new StorageDeviceInfo(1, "NVMe", true, 500_000_000_000);
        Assert.Null(StorageDecoder.Decode(info, new byte[512], NvmeIdentify(), null, NvmeSpace));
        Assert.Null(StorageDecoder.Decode(info, new byte[511], NvmeIdentify(), null, NvmeSpace));
    }

    [Fact]
    public void RawCapacityRemainsWhenThereIsNoMappedVolume()
    {
        var node = StorageDecoder.Decode(new(0, "HDD", false, HddSpace.TotalBytes), AtaSmart(), null, null, null)!;
        Assert.Contains(node.Sensors, s => s.Identifier == "/hdd/0/data/32");
        Assert.DoesNotContain(node.Sensors, s => s.Identifier == "/hdd/0/load/30");
        Assert.DoesNotContain(node.Sensors, s => s.Identifier == "/hdd/0/data/31");
    }

    private static double Value(SystemMonitor.Hardware.HardwareDto node, string suffix) =>
        node.Sensors.Single(s => s.Identifier == node.Identifier + suffix).Value!.Value;

    private sealed class FakeIo(bool readable) : IStorageIo
    {
        public IEnumerable<StorageDeviceInfo> Discover() =>
            [new(0, "Unsupported", false, 0), new(1, "Samsung SSD 970 EVO Plus 500GB", true, NvmeSpace.TotalBytes)];
        public byte[]? ReadNvmeLog(int number) => readable ? NvmeLog() : null;
        public byte[]? ReadNvmeIdentify(int number) => readable ? NvmeIdentify() : null;
        public byte[]? ReadAtaSmart(int number, bool thresholds) => null;
        public StorageSpace? ReadSpace(int number, ulong capacityBytes) => NvmeSpace;
    }
}
