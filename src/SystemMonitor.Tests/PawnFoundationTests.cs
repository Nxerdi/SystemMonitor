using SystemMonitor.Hardware;
using SystemMonitor.Hardware.Native.Pawn;
using Xunit;

namespace SystemMonitor.Tests;

public class PawnFoundationTests
{
    private sealed class FakeModule : IPawnSensorModule
    {
        public string Id { get; init; } = "fake";
        public bool Opens { get; init; } = true;
        public bool ThrowOnUpdate { get; set; }
        public int Updates;
        public bool Disposed;

        public bool TryOpen() => Opens;
        public void Update()
        {
            Updates++;
            if (ThrowOnUpdate) throw new InvalidOperationException("boom");
        }
        public IReadOnlyList<HardwareDto> Snapshot() => new[] { new HardwareDto { Identifier = $"/{Id}", Name = Id, Type = "cpu" } };
        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void ExecuteInputIsNamePaddedTo32BytesThenLittleEndianInt64()
    {
        var buffer = PawnIoModule.BuildExecuteInput("ioctl_read_msr", new long[] { 0x1A2, -1 });
        Assert.Equal(32 + 16, buffer.Length);
        Assert.Equal("ioctl_read_msr", System.Text.Encoding.ASCII.GetString(buffer, 0, 14));
        Assert.All(buffer.Skip(14).Take(18), b => Assert.Equal(0, b));
        Assert.Equal(0x1A2L, BitConverter.ToInt64(buffer, 32));
        Assert.Equal(-1L, BitConverter.ToInt64(buffer, 40));
    }

    [Fact]
    public void FunctionNameMustLeaveRoomForTerminator()
    {
        Assert.Throws<ArgumentException>(() => PawnIoModule.BuildExecuteInput(new string('x', 32), ReadOnlySpan<long>.Empty));
        Assert.Equal(32, PawnIoModule.BuildExecuteInput(new string('x', 31), ReadOnlySpan<long>.Empty).Length);
    }

    [Fact]
    public void AllExpectedBlobsAreEmbedded()
    {
        var names = PawnBlobs.Available();
        foreach (var expected in new[] { "IntelMSR", "LpcIO", "AMDFamily17", "AMDFamily10", "AMDFamily0F", "RyzenSMU", "SmbusI801", "SmbusPIIX4" })
        {
            Assert.Contains(expected, names);
            Assert.True(PawnBlobs.Get(expected).Length > 1000, expected);
        }
    }

    [Fact]
    public void UnknownBlobThrowsFileNotFound() =>
        Assert.Throws<FileNotFoundException>(() => PawnBlobs.Get("NoSuchModule"));

    [Fact]
    public void ModulesThatDoNotOpenAreSkippedAndOthersWork()
    {
        var mine = new FakeModule { Id = "mine" };
        var other = new FakeModule { Id = "other", Opens = false };
        using var source = new PawnHardwareSource(new[] { mine, other });

        Assert.Equal(new[] { "mine" }, source.Open());
        source.Update();

        Assert.Equal(1, mine.Updates);
        Assert.Equal(0, other.Updates);
        Assert.Equal(new[] { "/mine" }, source.EnumerateTree().Select(h => h.Identifier));
    }

    [Fact]
    public void ModuleIsDisabledAfterRepeatedFailuresWithoutAffectingOthers()
    {
        var bad = new FakeModule { Id = "bad", ThrowOnUpdate = true };
        var good = new FakeModule { Id = "good" };
        using var source = new PawnHardwareSource(new[] { bad, good });
        source.Open();

        for (var i = 0; i < PawnHardwareSource.MaxConsecutiveFailures + 3; i++) source.Update();

        Assert.Equal(PawnHardwareSource.MaxConsecutiveFailures, bad.Updates);
        Assert.Equal(PawnHardwareSource.MaxConsecutiveFailures + 3, good.Updates);
        Assert.Equal(new[] { "bad" }, source.DisabledModules);
        Assert.Equal(new[] { "/good" }, source.EnumerateTree().Select(h => h.Identifier));
    }

    [Fact]
    public void OneSuccessResetsTheFailureCounter()
    {
        var flaky = new FakeModule { Id = "flaky", ThrowOnUpdate = true };
        using var source = new PawnHardwareSource(new[] { flaky });
        source.Open();
        for (var i = 0; i < PawnHardwareSource.MaxConsecutiveFailures - 1; i++) source.Update();
        flaky.ThrowOnUpdate = false;
        source.Update();
        flaky.ThrowOnUpdate = true;
        for (var i = 0; i < PawnHardwareSource.MaxConsecutiveFailures - 1; i++) source.Update();

        Assert.Empty(source.DisabledModules);
    }

    [Fact]
    public void ModulesReportTheirStatusAndSensorCounts()
    {
        var active = new FakeModule { Id = "active" };
        var absent = new FakeModule { Id = "absent", Opens = false };
        var broken = new FakeModule { Id = "broken", ThrowOnUpdate = true };
        using var source = new PawnHardwareSource(new[] { active, absent, broken });
        source.Open();
        for (var i = 0; i < PawnHardwareSource.MaxConsecutiveFailures; i++) source.Update();

        var states = source.Modules().ToDictionary(m => m.Id);
        Assert.Equal(PawnModuleStatus.Active, states["active"].Status);
        Assert.Equal(PawnModuleStatus.NotApplicable, states["absent"].Status);
        // сбой при опросе переводит модуль в Failed с пояснением, а не оставляет Active
        Assert.Equal(PawnModuleStatus.Failed, states["broken"].Status);
        Assert.Contains("сбоев", states["broken"].Detail);
    }

    [Fact]
    public void ModuleDisabledByUserIsNeverOpened()
    {
        var wanted = new FakeModule { Id = "wanted" };
        var unwanted = new FakeModule { Id = "unwanted" };
        using var source = new PawnHardwareSource(new[] { wanted, unwanted }, new[] { "UNWANTED" }); // регистр id не важен

        Assert.Equal(new[] { "wanted" }, source.Open());
        source.Update();

        Assert.Equal(0, unwanted.Updates);
        Assert.Equal(PawnModuleStatus.DisabledByUser, source.Modules().Single(m => m.Id == "unwanted").Status);
        Assert.Equal(new[] { "/wanted" }, source.EnumerateTree().Select(h => h.Identifier));
    }

    [Fact]
    public void EveryRealModuleHasAReadableTitleAndKnownIdsAreStable()
    {
        var ids = PawnHardwareSource.KnownModuleIds();
        foreach (var expected in new[] { "intel-cpu", "amd-zen-cpu", "superio", "storage", "gpu-nvidia", "gpu-amd", "gpu-intel" })
        {
            Assert.Contains(expected, ids);
            Assert.NotEqual(expected, PawnModuleCatalog.TitleOf(expected)); // есть человекочитаемое название
        }
        Assert.Equal("unknown-x", PawnModuleCatalog.TitleOf("unknown-x"));
    }

    [Fact]
    public void DisposeReachesEveryModule()
    {
        var a = new FakeModule { Id = "a" };
        var b = new FakeModule { Id = "b" };
        new PawnHardwareSource(new[] { a, b }).Dispose();
        Assert.True(a.Disposed && b.Disposed);
    }

    [Fact]
    public void HostInfoReadsThisMachine()
    {
        var cpu = HostInfo.Cpu;
        Assert.False(string.IsNullOrWhiteSpace(cpu.Vendor));
        Assert.True(cpu.Family > 0);
        Assert.True(cpu.IsIntel || cpu.IsAmd);
    }
}
