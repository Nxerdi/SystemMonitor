using SystemMonitor.Configuration;
using SystemMonitor.Hardware;
using SystemMonitor.Hardware.Native;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware;

public static class SourceResolver
{
    /// <param name="allowKernelDriver">false — игровой режим: источники, поднимающие
    /// кольцевой драйвер (LibreHardwareMonitorLib), не создаются вообще.</param>
    public static IHardwareSource Create(AppConfig cfg, bool elevated, bool allowKernelDriver = true)
    {
        var source = cfg.Collector.Source.Trim().ToLowerInvariant();

        if (source == "mock") return new MockHardwareSource();
        if (source == "native") return new WindowsNativeSource();
        if (source == "composite") return CreateComposite(elevated, allowKernelDriver);
        if (source == "pawn") return CreatePawn(allowKernelDriver, cfg.Collector.DisabledModules);

        if (source == "embedded")
        {
            if (!allowKernelDriver)
            {
                AppLog.Info("game mode: source=embedded недоступен без драйвера, работаем нативно");
                return new WindowsNativeSource();
            }
            var only = new LibreHardwareSource();
            only.Open();
            AppLog.Info("collector source: embedded LibreHardwareMonitorLib");
            return only;
        }

        if (source == "wmi")
        {
            if (WmiHardwareSource.IsAvailable())
            {
                AppLog.Info("collector source: wmi bridge");
                return CreateWmi();
            }
            AppLog.Warn("source=wmi but WMI provider unavailable, falling back to composite");
        }

        return CreateComposite(elevated, allowKernelDriver);
    }

    private static IHardwareSource CreateComposite(bool elevated, bool allowKernelDriver)
    {
        var native = new WindowsNativeSource();

        if (!allowKernelDriver)
        {
            // WMI-мост читает данные у ОТДЕЛЬНО запущенного LHM GUI — сами драйвер не поднимаем
            if (WmiHardwareSource.IsAvailable())
            {
                var bridge = new WmiHardwareSource();
                bridge.Update();
                AppLog.Info("game mode: composite (WMI-мост к LHM + native), свой драйвер не грузим");
                return new CompositeSource(bridge, native);
            }
            AppLog.Info("game mode: только нативный слой — температуры и мощности CPU будут N/A");
            return native;
        }

        IHardwareSource lhm;
        if (elevated || !WmiHardwareSource.IsAvailable())
        {
            var lhs = new LibreHardwareSource();
            lhs.Open();
            lhm = lhs;
            AppLog.Info(elevated
                ? "collector: composite (LibreHardwareMonitorLib + native)"
                : "collector: composite (LibreHardwareMonitorLib non-elevated + native)");
        }
        else
        {
            var wmi = new WmiHardwareSource();
            wmi.Update();
            lhm = wmi;
            AppLog.Info("collector: composite (WMI bridge to LHM + native)");
        }
        return new CompositeSource(lhm, native);
    }

    /// <summary>
    /// Датчики без LibreHardwareMonitor: свои модули поверх PawnIO + нативный слой.
    /// Тот же запрет, что у LHM: в игровом режиме драйвер не поднимаем вовсе (античиты).
    /// </summary>
    private static IHardwareSource CreatePawn(bool allowKernelDriver, IReadOnlyCollection<string> disabledModules)
    {
        var native = new WindowsNativeSource();
        if (!allowKernelDriver)
        {
            AppLog.Info("game mode: source=pawn недоступен без драйвера, работаем нативно");
            return native;
        }

        var pawn = Native.Pawn.PawnHardwareSource.CreateDefault(disabledModules);
        var opened = pawn.Open();
        AppLog.Info($"collector: pawn (модули: {(opened.Count == 0 ? "нет" : string.Join(", ", opened))}) + native");
        return new CompositeSource(pawn, native);
    }

    private static IHardwareSource CreateWmi()
    {
        var s = new WmiHardwareSource();
        s.Update();
        return s;
    }
}
