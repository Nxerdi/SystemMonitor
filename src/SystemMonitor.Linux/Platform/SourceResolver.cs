using SystemMonitor.Configuration;
using SystemMonitor.Hardware.Linux;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware;

/// <summary>Выбор источника датчиков локальной вкладки. На Linux он один — свои чтения /proc, /sys и NVML; mock нужен для проверки интерфейса.</summary>
public static class SourceResolver
{
    /// <param name="allowKernelDriver">на Linux не используется (драйверов нет), оставлен ради общего вызова из CollectorService.</param>
    public static IHardwareSource Create(AppConfig cfg, bool elevated, bool allowKernelDriver = true)
    {
        var source = (cfg.Collector.Source ?? "auto").Trim().ToLowerInvariant();
        if (source == "mock") return new MockHardwareSource();

        // auto и любое другое значение: свои чтения /proc, /sys, NVML; драйверов и прав root не требуется
        var linux = new LinuxHardwareSource();
        AppLog.Info("collector source: linux (/proc, /sys, NVML, amdgpu, i915)");
        return linux;
    }
}
