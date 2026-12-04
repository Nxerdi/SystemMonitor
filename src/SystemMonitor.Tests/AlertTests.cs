using SystemMonitor.Configuration;
using SystemMonitor.Models;
using SystemMonitor.Monitoring;
using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

/// Тревоги: движок состояний, раскладка снапшота на метрики и сервис правил.
public class AlertTests
{
    private static AlertRule Rule(double threshold = 90, int forSeconds = 3, double hysteresis = 3,
                                  string condition = AlertCondition.Above, string metric = "cpu.temperature") => new()
    {
        Id = "r1",
        Name = "Перегрев CPU",
        Metric = metric,
        Condition = condition,
        Threshold = threshold,
        ForSeconds = forSeconds,
        Hysteresis = hysteresis,
        RepeatSeconds = 60
    };

    // ---------- движок ----------

    [Fact]
    public void FiresOnlyAfterConditionHoldsForRequiredTime()
    {
        var rule = Rule(forSeconds: 3);
        var st = new AlertRuleState();

        Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, 91, 100)); // условие только началось
        Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, 92, 102));
        Assert.Equal(AlertAction.Fire, AlertEngine.Step(rule, st, 93, 103)); // 3 с подряд
        Assert.True(st.Active);
    }

    [Fact]
    public void SingleSpikeDoesNotFire()
    {
        var rule = Rule(forSeconds: 5);
        var st = new AlertRuleState();

        Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, 95, 100));
        Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, 70, 101)); // выброс кончился
        Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, 95, 102)); // отсчёт начался заново
        Assert.False(st.Active);
    }

    [Fact]
    public void ExactThresholdCounts()
    {
        var rule = Rule(threshold: 90, forSeconds: 0);
        var st = new AlertRuleState();
        Assert.Equal(AlertAction.Fire, AlertEngine.Step(rule, st, 90, 10));
    }

    [Fact]
    public void HysteresisKeepsAlarmWhileValueHoversAtThreshold()
    {
        var rule = Rule(threshold: 90, forSeconds: 0, hysteresis: 3);
        var st = new AlertRuleState();
        Assert.Equal(AlertAction.Fire, AlertEngine.Step(rule, st, 91, 10));

        // 88 ниже порога, но не ниже 90-3 — тревога держится
        Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, 88, 11));
        Assert.True(st.Active);

        Assert.Equal(AlertAction.Clear, AlertEngine.Step(rule, st, 86, 12));
        Assert.False(st.Active);
    }

    [Fact]
    public void ClearAlsoWaitsForHoldTime()
    {
        var rule = Rule(threshold: 90, forSeconds: 3, hysteresis: 0);
        var st = new AlertRuleState();
        for (var t = 0; t <= 3; t++) AlertEngine.Step(rule, st, 95, t);
        Assert.True(st.Active);

        Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, 50, 10));
        Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, 50, 12));
        Assert.Equal(AlertAction.Clear, AlertEngine.Step(rule, st, 50, 13));
    }

    [Fact]
    public void RepeatsWhileActiveOnConfiguredCadence()
    {
        var rule = Rule(forSeconds: 0);
        rule.RepeatSeconds = 30;
        var st = new AlertRuleState();

        Assert.Equal(AlertAction.Fire, AlertEngine.Step(rule, st, 95, 1000));
        Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, 95, 1020));
        Assert.Equal(AlertAction.Repeat, AlertEngine.Step(rule, st, 95, 1030));
        Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, 95, 1050));
        Assert.Equal(AlertAction.Repeat, AlertEngine.Step(rule, st, 95, 1060));
    }

    [Fact]
    public void ZeroRepeatMeansSignalOnce()
    {
        var rule = Rule(forSeconds: 0);
        rule.RepeatSeconds = 0;
        var st = new AlertRuleState();

        Assert.Equal(AlertAction.Fire, AlertEngine.Step(rule, st, 95, 0));
        for (var t = 1; t < 5000; t += 500)
            Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, 95, t));
    }

    [Fact]
    public void MissingSensorNeverFiresAndClearsActiveAlarm()
    {
        var rule = Rule(forSeconds: 0);
        var st = new AlertRuleState();

        Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, null, 1));
        Assert.False(st.Active);

        Assert.Equal(AlertAction.Fire, AlertEngine.Step(rule, st, 95, 2));
        Assert.Equal(AlertAction.Clear, AlertEngine.Step(rule, st, null, 3));
    }

    [Fact]
    public void BelowConditionWorksMirrored()
    {
        var rule = Rule(threshold: 300, forSeconds: 0, hysteresis: 50, condition: AlertCondition.Below, metric: "fan.rpm");
        var st = new AlertRuleState();

        Assert.Equal(AlertAction.Fire, AlertEngine.Step(rule, st, 250, 1));
        Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, 320, 2)); // ещё в зоне гистерезиса
        Assert.Equal(AlertAction.Clear, AlertEngine.Step(rule, st, 360, 3));
    }

    [Fact]
    public void DisablingRuleClearsRunningAlarm()
    {
        var rule = Rule(forSeconds: 0);
        var st = new AlertRuleState();
        Assert.Equal(AlertAction.Fire, AlertEngine.Step(rule, st, 95, 1));

        rule.Enabled = false;
        Assert.Equal(AlertAction.Clear, AlertEngine.Step(rule, st, 95, 2));
        Assert.Equal(AlertAction.None, AlertEngine.Step(rule, st, 95, 3));
    }

    [Theory]
    [InlineData("local", "local", true)]
    [InlineData("*", "remote-1", true)]
    [InlineData("", "remote-1", true)]
    [InlineData("local", "remote-1", false)]
    [InlineData("remote-1", "remote-1", true)]
    public void RuleTabScopeIsRespected(string ruleTab, string tabId, bool expected)
    {
        var rule = Rule();
        rule.Tab = ruleTab;
        Assert.Equal(expected, AlertEngine.AppliesTo(rule, tabId));
    }

    // ---------- метрики ----------

    private static SystemSnapshot Snap()
    {
        var snap = new SystemSnapshot
        {
            Timestamp = 1000,
            Cpu = new CpuSnapshot { Temperature = 93, Load = 42 },
            Memory = new MemorySnapshot { Load = 55 }
        };
        snap.Gpus.Add(new GpuSnapshot { Index = 0, Id = "gpu0", Name = "NVIDIA RTX", Temperature = 61, Hotspot = 70 });
        snap.Storage.Add(new StorageSnapshot { Id = "hdd-0", Model = "HGST HTS", Temperature = 34 });
        snap.Network.Add(new NetworkSnapshot { Id = "eth0", Name = "Ethernet", UploadBytesSec = 100, DownloadBytesSec = 900 });
        snap.Network.Add(new NetworkSnapshot { Id = "wifi", Name = "Wi-Fi", UploadBytesSec = 50, DownloadBytesSec = null });
        return snap;
    }

    [Fact]
    public void MetricKeysReadsEverySectionOfSnapshot()
    {
        var snap = Snap();
        Assert.Equal(93, MetricKeys.Read(snap, "cpu.temperature"));
        Assert.Equal(70, MetricKeys.Read(snap, "gpu0.hotspot"));
        Assert.Equal(55, MetricKeys.Read(snap, "memory.load"));
        Assert.Equal(34, MetricKeys.Read(snap, "storage.hdd-0.temperature"));
        Assert.Equal(900, MetricKeys.Read(snap, "net.eth0.download"));
        Assert.Equal(150, MetricKeys.Read(snap, "net.upload"));   // сумма по интерфейсам
        Assert.Equal(900, MetricKeys.Read(snap, "net.download")); // null-интерфейс не мешает
    }

    [Fact]
    public void UnknownMetricIsNullNotAnException()
    {
        Assert.Null(MetricKeys.Read(Snap(), "cpu.flux_capacitor"));
        Assert.Null(MetricKeys.Read(Snap(), ""));
        Assert.Equal("cpu.flux", MetricKeys.Label(Snap(), "cpu.flux"));
    }

    [Fact]
    public void CatalogLabelsUseHardwareNames()
    {
        var catalog = MetricKeys.Catalog(Snap());
        Assert.Contains(catalog, m => m.Key == "gpu0.temperature" && m.Label.Contains("NVIDIA RTX"));
        Assert.Contains(catalog, m => m.Key == "storage.hdd-0.temperature" && m.Label.Contains("HGST"));
        Assert.Contains(catalog, m => m.Key == "cpu.temperature" && m.Unit == "°C");
        Assert.Contains(catalog, m => m.Key == "net.eth0.upload" && m.Unit == "B/s");
    }

    [Fact]
    public void EmptySnapshotProducesNoMetricsButDoesNotThrow()
    {
        var empty = new SystemSnapshot { Timestamp = 1 };
        Assert.Empty(MetricKeys.Catalog(empty));
        Assert.Null(MetricKeys.Read(empty, "cpu.temperature"));
    }

    [Fact]
    public void HistoryStillGetsTheSameKeysAfterSharedFlattening()
    {
        var store = new HistoryStore(new AppConfig());
        store.AppendSnapshot(Snap());
        var keys = store.Keys.ToHashSet();

        Assert.Contains("cpu.temperature", keys);
        Assert.Contains("gpu0.memory_load", keys);
        Assert.Contains("storage.hdd-0.temperature", keys);
        Assert.Contains("net.upload", keys);
        Assert.Contains("net.wifi.download", keys);
    }

    // ---------- сервис ----------

    private static AlertService Service(params AlertRule[] rules)
    {
        var cfg = new AppConfig();
        cfg.Alerts.Rules.AddRange(rules);
        // пустой ConfigPath — сервис ничего не пишет на диск
        return new AlertService(cfg, new RuntimeInfo { ConfigPath = "" });
    }

    [Fact]
    public void ServiceRaisesEventWithReadableText()
    {
        var rule = Rule(threshold: 90, forSeconds: 0);
        var svc = Service(rule);
        var seen = new List<AlertEvent>();
        svc.Raised += e => seen.Add(e);

        svc.Evaluate("local", "PC", Snap());

        var ev = Assert.Single(seen);
        Assert.Equal("fired", ev.State);
        Assert.Equal("r1", ev.RuleId);
        Assert.Equal(93, ev.Value);
        Assert.Contains("Перегрев CPU", ev.Text);
        Assert.Contains("90", ev.Text);
        Assert.True(svc.IsActive("local", "r1"));
        Assert.Single(svc.Active());
    }

    [Fact]
    public void EventIdsIncreaseAcrossFireClearFireWithinOneSecond()
    {
        var svc = Service(Rule(forSeconds: 0, hysteresis: 0));
        svc.Evaluate("local", "PC", Snap());
        var cool = Snap();
        cool.Cpu!.Temperature = 50;
        svc.Evaluate("local", "PC", cool);
        svc.Evaluate("local", "PC", Snap());

        var events = svc.RecentEvents().Reverse().ToList();
        Assert.Equal(new[] { "fired", "cleared", "fired" }, events.Select(e => e.State));
        Assert.All(events, e => Assert.Equal(1000, e.Timestamp));
        Assert.Equal(3, events.Select(e => e.Id).Distinct().Count());
        Assert.True(events[0].Id < events[1].Id);
        Assert.True(events[1].Id < events[2].Id);
    }

    [Fact]
    public void EveryRaisedEventHasPositiveId()
    {
        var svc = Service(Rule(forSeconds: 0, hysteresis: 0));
        var seen = new List<AlertEvent>();
        svc.Raised += e => seen.Add(e);

        svc.Evaluate("local", "PC", Snap());
        var repeat = Snap();
        repeat.Timestamp += 60;
        svc.Evaluate("local", "PC", repeat);
        var cool = Snap();
        cool.Cpu!.Temperature = 50;
        cool.Timestamp += 61;
        svc.Evaluate("local", "PC", cool);

        Assert.Equal(new[] { "fired", "repeat", "cleared" }, seen.Select(e => e.State));
        Assert.All(seen, e => Assert.True(e.Id > 0));
        var journal = svc.RecentEvents().Reverse().ToList();
        for (var i = 0; i < seen.Count; i++)
            Assert.Same(seen[i], journal[i]);
    }

    [Fact]
    public void EventIdsIncreaseAcrossServiceInstances()
    {
        var first = Service(Rule(forSeconds: 0));
        var second = Service(Rule(forSeconds: 0));
        first.Evaluate("local", "PC", Snap());
        second.Evaluate("local", "PC", Snap());

        Assert.True(Assert.Single(first.RecentEvents()).Id < Assert.Single(second.RecentEvents()).Id);
    }

    [Fact]
    public void ServiceSkipsRulesOfOtherTabs()
    {
        var rule = Rule(threshold: 90, forSeconds: 0);
        rule.Tab = "remote-1";
        var svc = Service(rule);
        var seen = 0;
        svc.Raised += _ => seen++;

        svc.Evaluate("local", "PC", Snap());

        Assert.Equal(0, seen);
        Assert.Empty(svc.Active());
    }

    [Fact]
    public void GlobalSwitchStopsEvaluation()
    {
        var svc = Service(Rule(threshold: 90, forSeconds: 0));
        svc.UpdateSettings(enabled: false, sound: null);

        svc.Evaluate("local", "PC", Snap());

        Assert.Empty(svc.Active());
        Assert.Empty(svc.RecentEvents());
    }

    [Fact]
    public void ClearedAlarmLeavesActiveListButStaysInLog()
    {
        var svc = Service(Rule(threshold: 90, forSeconds: 0, hysteresis: 0));
        svc.Evaluate("local", "PC", Snap());

        var cool = Snap();
        cool.Cpu!.Temperature = 50;
        cool.Timestamp = 1001;
        svc.Evaluate("local", "PC", cool);

        Assert.Empty(svc.Active());
        Assert.Equal(2, svc.RecentEvents().Count);
        Assert.Equal("cleared", svc.RecentEvents()[0].State); // журнал новыми вперёд
    }

    [Fact]
    public void UpsertCreatesRuleWithUniqueIdAndUpdatesExisting()
    {
        var svc = Service();
        var (first, err1) = svc.Upsert(new AlertRule { Metric = "cpu.temperature", Threshold = 90 });
        var (second, err2) = svc.Upsert(new AlertRule { Metric = "cpu.temperature", Threshold = 95 });

        Assert.Null(err1);
        Assert.Null(err2);
        Assert.Equal("cpu-temperature", first!.Id);
        Assert.Equal("cpu-temperature-2", second!.Id);

        var (updated, err3) = svc.Upsert(new AlertRule { Id = first.Id, Metric = "cpu.load", Threshold = 99 });
        Assert.Null(err3);
        Assert.Equal(2, svc.Rules().Count);
        Assert.Equal("cpu.load", updated!.Metric);
        Assert.Equal(99, updated.Threshold);
    }

    [Fact]
    public void UpsertRejectsRuleWithoutMetric()
    {
        var svc = Service();
        var (rule, error) = svc.Upsert(new AlertRule { Metric = "  ", Threshold = 1 });
        Assert.Null(rule);
        Assert.NotNull(error);
        Assert.Empty(svc.Rules());
    }

    [Fact]
    public void RemovingRuleAlsoDropsItsRunningAlarm()
    {
        var svc = Service(Rule(threshold: 90, forSeconds: 0));
        svc.Evaluate("local", "PC", Snap());
        Assert.Single(svc.Active());

        Assert.True(svc.Remove("r1"));
        Assert.Empty(svc.Active());
        Assert.False(svc.IsActive("local", "r1"));
        Assert.False(svc.Remove("r1"));
    }

    [Fact]
    public void EditingRuleRestartsItsCounting()
    {
        var svc = Service(Rule(threshold: 90, forSeconds: 0));
        svc.Evaluate("local", "PC", Snap());
        Assert.True(svc.IsActive("local", "r1"));

        svc.Upsert(new AlertRule { Id = "r1", Metric = "cpu.temperature", Threshold = 95, ForSeconds = 10 });
        Assert.False(svc.IsActive("local", "r1"));
    }

    [Fact]
    public void NormalizeKeepsValuesInSaneBounds()
    {
        var rule = new AlertRule
        {
            Metric = " cpu.load ",
            Condition = "BELOW",
            ForSeconds = -5,
            RepeatSeconds = 1,
            Hysteresis = -2,
            Tab = "  "
        };
        AlertService.Normalize(rule);

        Assert.Equal("cpu.load", rule.Metric);
        Assert.Equal(AlertCondition.Below, rule.Condition);
        Assert.Equal(0, rule.ForSeconds);
        Assert.Equal(5, rule.RepeatSeconds); // либо 0, либо не чаще пяти секунд
        Assert.Equal(0, rule.Hysteresis);
        Assert.Equal("local", rule.Tab);
    }

    [Fact]
    public void DefaultRuleWatchesCpuAt90()
    {
        var rule = Assert.Single(AlertsConfig.Defaults());
        Assert.Equal("cpu.temperature", rule.Metric);
        Assert.Equal(90, rule.Threshold);
        Assert.True(rule.Sound);
    }

    [Fact]
    public void ConfigWithoutAlertsSectionIsDetected()
    {
        Assert.False(ConfigService.HasSection("{ \"server\": { \"port\": 8080 } }", "alerts"));
        Assert.True(ConfigService.HasSection("{ \"alerts\": { \"enabled\": false } }", "alerts"));
        Assert.True(ConfigService.HasSection("{ \"Alerts\": { } }", "alerts"));
        Assert.False(ConfigService.HasSection("не json", "alerts"));
    }
}
