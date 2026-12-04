using SystemMonitor.Hardware.Native.Tuning;
using Xunit;

namespace SystemMonitor.Tests;

public sealed class GpuTuningTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "SM-GpuTests-" + Guid.NewGuid().ToString("N"));
    private DateTimeOffset _now = DateTimeOffset.UtcNow;
    private readonly FakeBackend _backend = new();
    private GpuTuningController Controller() => new(_backend, Path.Combine(_dir, "profiles.json"), () => _now, false);
    private static TuningCommand Apply(int watts = 110) => new() { Operation = "apply", GpuId = "GPU-A", Settings = new() { PowerWatts = watts, CoreOffsetMhz = -15, MemoryOffsetMhz = -25, FanMode = "auto" } };

    [Fact] public void LoweringOnlyPowerOnAHotGpuIsAllowedAndHeatDoesNotRaiseItBack()
    {
        using var controller = Controller();
        _backend.Device = _backend.Device with { Temperature = 84 };
        var result = controller.Execute(new() { Operation = "apply", GpuId = "GPU-A", Settings = _backend.Device.Current with { PowerWatts = 120 } });
        Assert.True(result.Ok, result.Error);
        if (result.TrialId is not null) Assert.True(controller.Execute(new() { Operation = "confirm", TrialId = result.TrialId }).Ok);
        controller.Tick();
        Assert.Equal(120, _backend.Device.Current.PowerWatts);
        Assert.Equal(120, controller.Execute(new()).Active["GPU-A"].PowerWatts);
        Assert.False(controller.Execute(new() { Operation = "apply", GpuId = "GPU-A", Settings = _backend.Device.Current with { PowerWatts = 130 } }).Ok);
        Assert.False(controller.Execute(new() { Operation = "apply", GpuId = "GPU-A", Settings = _backend.Device.Current with { PowerWatts = 110, CoreOffsetMhz = 100 } }).Ok);
    }

    [Fact] public void ReadingAndValidationNeverWriteHardware()
    {
        using var controller = Controller();
        Assert.True(controller.Execute(new()).Ok);
        Assert.False(controller.Execute(Apply(500)).Ok);
        Assert.False(controller.Execute(Apply() with { GpuId = "GPU-B" }).Ok);
        Assert.Equal(0, _backend.Writes);
    }
    [Fact] public void TimeoutReturnsOriginalEvenWithoutClient()
    {
        using var controller = Controller();
        var trial = controller.Execute(Apply()); Assert.True(trial.Ok); Assert.NotNull(trial.TrialId);
        Assert.Equal(110, _backend.Device.Current.PowerWatts);
        _now = _now.AddSeconds(61); controller.Tick();
        Assert.Equal(150, _backend.Device.Current.PowerWatts);
        Assert.Null(controller.Execute(new()).TrialId);
    }
    [Fact] public void PartialFailureRestoresAndFailedRollbackStaysVisibleAndRetryable()
    {
        using var controller = Controller();
        _backend.FailApply = true; _backend.FailRestore = true;
        var failed = controller.Execute(Apply()); Assert.False(failed.Ok); Assert.Contains("GPU-A", failed.Recovery);
        Assert.Contains("Откат не завершён", failed.Error!);
        _backend.FailRestore = false; controller.Tick();
        Assert.Equal(150, _backend.Device.Current.PowerWatts);
        Assert.Empty(controller.Execute(new()).Recovery);
    }
    [Fact] public void ConfirmIsBoundToTrialAndCannotConfirmAnExpiredTrial()
    {
        using var controller = Controller();
        var trial = controller.Execute(Apply());
        Assert.False(controller.Execute(new() { Operation = "confirm", TrialId = "wrong" }).Ok);
        _now = _now.AddSeconds(61);
        Assert.False(controller.Execute(new() { Operation = "confirm", TrialId = trial.TrialId! }).Ok);
        Assert.Equal(150, _backend.Device.Current.PowerWatts);
    }
    [Fact] public void CancelSecondTrialRestoresThePreviousConfirmedProfile()
    {
        using var controller = Controller();
        var first = controller.Execute(Apply());
        Assert.True(controller.Execute(new() { Operation = "confirm", TrialId = first.TrialId! }).Ok);
        var second = controller.Execute(Apply(120));
        Assert.True(controller.Execute(new() { Operation = "cancel", TrialId = second.TrialId! }).Ok);
        Assert.Equal(110, _backend.Device.Current.PowerWatts);
        Assert.Equal(110, controller.Execute(new()).Active["GPU-A"].PowerWatts);
    }
    [Theory] [InlineData(true)] [InlineData(false)]
    public void HeatOrMissingTemperatureRestoresOriginal(bool missing)
    {
        using var controller = Controller();
        var trial = controller.Execute(Apply()); controller.Execute(new() { Operation = "confirm", TrialId = trial.TrialId! });
        _backend.Device = _backend.Device with { Temperature = missing ? null : 80 };
        controller.Tick(); var view = controller.Execute(new());
        Assert.Empty(view.Active); Assert.Empty(view.Autostart); Assert.Equal(150, _backend.Device.Current.PowerWatts);
    }
    [Fact] public void ConflictAndMissingPrivilegesBlockWrites()
    {
        using var controller = Controller();
        _backend.Conflict = "Afterburner"; Assert.False(controller.Execute(Apply()).Ok);
        _backend.Conflict = null; _backend.Elevated = false; Assert.False(controller.Execute(Apply()).Ok);
        Assert.Equal(0, _backend.Writes);
    }
    [Fact] public void ProfilesAreBoundToUuidAndRequireConfirmation()
    {
        using var controller = Controller();
        var trial = controller.Execute(Apply());
        Assert.False(controller.Execute(new() { Operation = "save_profile", GpuId = "GPU-A", Name = "T" }).Ok);
        controller.Execute(new() { Operation = "confirm", TrialId = trial.TrialId! });
        Assert.True(controller.Execute(new() { Operation = "save_profile", GpuId = "GPU-A", Name = "T" }).Ok);
        var profile = Assert.Single(controller.Execute(new()).Profiles);
        Assert.False(controller.Execute(new() { Operation = "autostart", GpuId = "GPU-B", ProfileId = profile.Id, Autostart = true }).Ok);
    }
    [Fact] public void CurveRequiresOrderedPointsAndInterpolates()
    {
        Assert.Equal(60, GpuTuningController.CurveSpeed([new(40, 40), new(60, 80)], 50));
        Assert.Throws<ArgumentException>(() => GpuTuningController.Validate(_backend.Device, new() { FanMode = "curve", FanCurve = [new(60, 60), new(40, 80)] }));
    }
    [Fact] public void RecoveryJournalMustBeWrittenBeforeHardwareChanges()
    {
        Directory.CreateDirectory(_dir); var path = Path.Combine(_dir, "blocked"); Directory.CreateDirectory(path);
        using var controller = new GpuTuningController(_backend, path, () => _now, false);
        Assert.False(controller.Execute(Apply()).Ok); Assert.Equal(0, _backend.Writes);
    }
    [Fact] public void SignaturesRejectTamperingStalenessAndReplay()
    {
        string key = TuningSignature.NewKey(), time = "1000", nonce = Guid.NewGuid().ToString("N"), body = "{}";
        var guard = new TuningSignature(); var signature = TuningSignature.Sign(key, "request", time, nonce, body);
        Assert.False(guard.Verify(key, time, nonce, "{x}", signature, 1000));
        Assert.False(guard.Verify(key, time, nonce, body, signature, 1061));
        Assert.True(guard.Verify(key, time, nonce, body, signature, 1000));
        Assert.False(guard.Verify(key, time, nonce, body, signature, 1000));
        Assert.False(TuningSignature.Matches(TuningSignature.Sign(key, "response", time, nonce, body), signature));
    }
    [Fact] public void DamagedProfilesNeverOverwriteRecoveryOrPreventMonitoring()
    {
        Directory.CreateDirectory(_dir); var path = Path.Combine(_dir, "profiles.json"); File.WriteAllText(path, "{bad");
        using (var controller = Controller())
        {
            Assert.False(controller.Execute(new()).Ok);
            Assert.False(controller.Execute(Apply()).Ok);
        }
        Assert.Equal("{bad", File.ReadAllText(path)); Assert.Equal(0, _backend.Writes);
    }
    [Fact] public void StartupRestoresCrashJournalAndDisablesUnconfirmedAutostart()
    {
        Directory.CreateDirectory(_dir); var path = Path.Combine(_dir, "profiles.json");
        var original = _backend.Device;
        var data = new GpuTuningController.TuningStorage { Recovery = new() { ["GPU-A"] = original }, PendingTrial = true,
            Autostart = new() { ["GPU-A"] = "profile" } };
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(data, TuningJson.Options));
        _backend.Device = original with { Current = original.Current with { PowerWatts = 110 } };
        using var controller = Controller(); var result = controller.Execute(new());
        Assert.True(result.Ok); Assert.Equal(150, result.Devices[0].Current.PowerWatts); Assert.Empty(result.Autostart); Assert.Empty(result.Recovery);
    }
    [Fact] public void LegacyAutostartIsIgnoredAndSavedProfileRemainsAvailable()
    {
        using (var first = Controller())
        {
            var trial = first.Execute(Apply()); first.Execute(new() { Operation = "confirm", TrialId = trial.TrialId! });
            first.Execute(new() { Operation = "save_profile", GpuId = "GPU-A", Name = "Auto" });
            var profile = Assert.Single(first.Execute(new()).Profiles);
            Assert.False(first.Execute(new() { Operation = "autostart", GpuId = "GPU-A", ProfileId = profile.Id, Autostart = true }).Ok);
        }
        Assert.Equal(150, _backend.Device.Current.PowerWatts);
        string path = Path.Combine(_dir, "profiles.json");
        var saved = System.Text.Json.JsonSerializer.Deserialize<GpuTuningController.TuningStorage>(File.ReadAllText(path), TuningJson.Options)!;
        saved.Autostart["GPU-A"] = Assert.Single(saved.Profiles).Id;
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(saved, TuningJson.Options));
        int writes = _backend.Writes;
        using var restarted = Controller(); var view = restarted.Execute(new());
        Assert.True(view.Ok); Assert.Equal(150, _backend.Device.Current.PowerWatts);
        Assert.Equal(writes, _backend.Writes);
        Assert.Single(view.Profiles);
        Assert.Empty(view.Autostart);
    }
    [Fact] public void VfCurveValidationBindsEveryVoltageAndProtectsFirstPoint()
    {
        var curve = new VfCurve(Enumerable.Range(0, 30).Select(i => new VfPoint(i, 450000 + i * 6250, 800000 + i * 15000, 0)).ToList());
        var edits = curve.Points.Select(p => new VfEdit(p.Index, p.VoltageUv, p.OffsetKhz)).ToList();
        NvidiaVfCurve.Validate(curve, edits);
        var changed = edits.ToList(); changed[12] = changed[12] with { OffsetKhz = -15000 }; NvidiaVfCurve.Validate(curve, changed);
        changed[0] = changed[0] with { OffsetKhz = 15000 }; Assert.Throws<ArgumentException>(() => NvidiaVfCurve.Validate(curve, changed));
        changed = edits.ToList(); changed[10] = changed[10] with { VoltageUv = changed[10].VoltageUv + 1 }; Assert.Throws<ArgumentException>(() => NvidiaVfCurve.Validate(curve, changed));
        changed = edits.ToList(); changed[10] = changed[10] with { OffsetKhz = 1000001 }; Assert.Throws<ArgumentException>(() => NvidiaVfCurve.Validate(curve, changed));
        Assert.Throws<ArgumentException>(() => NvidiaVfCurve.Validate(curve, edits.Take(20).ToList()));
    }
    [Fact] public void VfCurveCannotBeCombinedWithGlobalCoreOffsetAndRawTableIsNotExposed()
    {
        using var controller = Controller();
        var curve = new VfCurve(Enumerable.Range(0, 30).Select(i => new VfPoint(i, 450000 + i * 6250, 800000 + i * 15000, 0)).ToList());
        _backend.Device = _backend.Device with { VfCurve = curve, PciBus = 1, VfTable = new byte[9248] };
        Assert.Null(controller.Execute(new()).Devices[0].VfTable);
        var settings = new TuningSettings { CoreOffsetMhz = 0, VfCurve = curve.Points.Select(p => new VfEdit(p.Index, p.VoltageUv, 0)).ToList() };
        Assert.False(controller.Execute(new() { Operation = "apply", GpuId = "GPU-A", Settings = settings }).Ok); Assert.Equal(0, _backend.Writes);
    }
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }
    private sealed class FakeBackend : IGpuTuningBackend
    {
        public bool Elevated { get; set; } = true;
        public string? Conflict { get; set; }
        public int Writes;
        public bool FailApply, FailRestore;
        public TuningDevice Device = new() { Id = "GPU-A", Temperature = 45, PowerRange = new(100, 200), CoreRange = new(-1000, 1000), MemoryRange = new(-2000, 6000),
            FanRange = new(30, 100), Current = new() { PowerWatts = 150, CoreOffsetMhz = 0, MemoryOffsetMhz = 0 }, Fans = [new(0, 40, "auto")] };
        public IReadOnlyList<TuningDevice> Read() => [Device];
        public void Apply(string gpuId, TuningSettings settings) { Writes++; Device = Device with { Current = settings }; if (FailApply) throw new InvalidOperationException("Simulated write failure"); }
        public void Restore(string gpuId, TuningDevice before) { if (FailRestore) throw new InvalidOperationException("Simulated restore failure"); Device = before; }
        public void Dispose() { }
    }
}
