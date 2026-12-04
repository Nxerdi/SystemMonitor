using SystemMonitor.Hardware.Smart;
using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

/// Парсер ATA SMART и сопоставление дисков — чистые функции, железо не трогаем.
public class SmartTests
{
    /// Собирает буфер VendorSpecific в формате драйвера: 2 байта revision,
    /// далее записи по 12 байт (id, flags, value, worst, raw[6], reserved).
    private static byte[] Data(params (int Id, int Value, int Worst, long Raw)[] entries)
    {
        var buf = new byte[512];
        buf[0] = 0x10;
        int i = AtaSmart.FirstEntryOffset;
        foreach (var (id, value, worst, raw) in entries)
        {
            buf[i] = (byte)id;
            buf[i + 1] = 0x0B;
            buf[i + 3] = (byte)value;
            buf[i + 4] = (byte)worst;
            for (int b = 0; b < 6; b++) buf[i + 5 + b] = (byte)((raw >> (8 * b)) & 0xFF);
            i += AtaSmart.EntrySize;
        }
        return buf;
    }

    private static byte[] Thresholds(params (int Id, int Threshold)[] entries)
    {
        var buf = new byte[512];
        int i = AtaSmart.FirstEntryOffset;
        foreach (var (id, th) in entries)
        {
            buf[i] = (byte)id;
            buf[i + 1] = (byte)th;
            i += AtaSmart.EntrySize;
        }
        return buf;
    }

    [Fact]
    public void Parse_ReadsIdValueWorstAndRaw()
    {
        var attrs = AtaSmart.Parse(Data((5, 100, 100, 0), (9, 88, 88, 13245), (194, 62, 45, 38)), null);

        Assert.Equal(3, attrs.Count);
        Assert.Equal("Reallocated Sectors Count", attrs[0].Name);
        Assert.Equal(9, attrs[1].Id);
        Assert.Equal(13245, attrs[1].Raw);
        Assert.Equal(88, attrs[1].Value);
        Assert.Equal(194, attrs[2].Id);
        Assert.Equal(62, attrs[2].Value);
        Assert.Equal(45, attrs[2].Worst);
        Assert.Null(attrs[0].Threshold);
        Assert.Null(attrs[0].Ok);
    }

    [Fact]
    public void Parse_ReadsSixByteRawValues()
    {
        const long big = 0x1122_3344_5566;
        var attrs = AtaSmart.Parse(Data((241, 100, 100, big)), null);
        Assert.Equal(big, attrs[0].Raw);
        Assert.Equal($"{big} LBA", attrs[0].RawText);
    }

    [Fact]
    public void Parse_AppliesThresholdsAndOkFlag()
    {
        var attrs = AtaSmart.Parse(
            Data((5, 100, 100, 0), (197, 40, 40, 12)),
            Thresholds((5, 10), (197, 50)));

        var realloc = attrs.Single(a => a.Id == 5);
        var pending = attrs.Single(a => a.Id == 197);
        Assert.Equal(10, realloc.Threshold);
        Assert.True(realloc.Ok);
        Assert.Equal(50, pending.Threshold);
        Assert.False(pending.Ok);          // 40 <= 50 → диск за порогом отказа
        Assert.True(pending.Critical);
    }

    [Fact]
    public void Parse_SkipsEmptyEntriesAndTolerantToShortBuffer()
    {
        Assert.Empty(AtaSmart.Parse(new byte[512], null));           // все id == 0
        Assert.Empty(AtaSmart.Parse(new byte[4], null));
        Assert.Empty(AtaSmart.Parse(Array.Empty<byte>(), null));
        Assert.Empty(AtaSmart.Parse(null!, null));
    }

    [Fact]
    public void Parse_StopsAtThirtyEntries()
    {
        var many = Enumerable.Range(1, 40).Select(i => (i, 100, 100, (long)i)).ToArray();
        Assert.Equal(AtaSmart.MaxEntries, AtaSmart.Parse(Data(many), null).Count);
    }

    [Fact]
    public void RawText_DecodesTemperatureAndHours()
    {
        Assert.Equal("38 °C", AtaSmart.RawText(194, 0x0018_0000_0026));   // младший байт = 0x26 = 38
        Assert.Equal("13245 ч", AtaSmart.RawText(9, 13245));
        Assert.Equal("777", AtaSmart.RawText(4, 777));
    }

    [Fact]
    public void TemperatureAndPowerOnHours_ComeFromAttributes()
    {
        var attrs = AtaSmart.Parse(Data((9, 90, 90, 13245), (194, 62, 45, 0x0018_0000_0026)), null);
        Assert.Equal(38, AtaSmart.TemperatureOf(attrs));
        Assert.Equal(13245, AtaSmart.PowerOnHoursOf(attrs));
    }

    [Fact]
    public void Health_PrefersSsdLifeLeftAttribute()
    {
        var attrs = AtaSmart.Parse(Data((231, 93, 93, 93), (5, 100, 100, 0)), Thresholds((5, 10)));
        Assert.Equal(93, AtaSmart.HealthOf(attrs));
    }

    [Fact]
    public void Health_FallsBackToWorstCriticalMargin()
    {
        // 197: value 55, threshold 50 → запас (55-50)/(100-50) = 10 %
        var attrs = AtaSmart.Parse(Data((197, 55, 55, 4)), Thresholds((197, 50)));
        Assert.Equal(10, AtaSmart.HealthOf(attrs));
        Assert.Null(AtaSmart.HealthOf(new List<Models.SmartAttribute>()));
    }

    [Fact]
    public void NameOf_KnownAndUnknownIds()
    {
        Assert.Equal("Power-On Hours", AtaSmart.NameOf(9));
        Assert.Equal("Current Pending Sector Count", AtaSmart.NameOf(197));
        Assert.StartsWith("Unknown attribute", AtaSmart.NameOf(123));
    }

    [Theory]
    [InlineData("-native-pd-1", 1)]
    [InlineData("-nvme-2", 2)]
    [InlineData("-hdd-0", 0)]
    [InlineData("/nvme/3", 3)]
    [InlineData("-lpc-nct6798d", null)]
    [InlineData("", null)]
    public void DriveIndexOf_ParsesPhysicalDriveNumber(string diskId, int? expected)
        => Assert.Equal(expected, SmartService.DriveIndexOf(diskId));

    [Fact]
    public void MatchInstance_MatchesWmiInstanceNameToPnpDeviceId()
    {
        var instances = new[]
        {
            @"SCSI\Disk&Ven_&Prod_HGST_HTE721010A9E630\4&2b93b3b6&0&000000_0",
            @"SCSI\Disk&Ven_NVMe&Prod_Samsung_SSD_970\5&1c2a3b4c&0&000000_0"
        };
        var pnp = @"SCSI\DISK&VEN_&PROD_HGST_HTE721010A9E630\4&2B93B3B6&0&000000";

        Assert.Equal(instances[0], SmartService.MatchInstance(instances, pnp));
        Assert.Null(SmartService.MatchInstance(instances, @"IDE\DiskOther\1&2"));
        Assert.Null(SmartService.MatchInstance(instances, ""));
    }
}
