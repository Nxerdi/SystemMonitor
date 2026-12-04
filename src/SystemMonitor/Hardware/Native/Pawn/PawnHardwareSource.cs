using System.Diagnostics;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware.Native.Pawn;

/// <summary>Что сейчас с модулем источника pawn — для окна настроек.</summary>
public enum PawnModuleStatus
{
    /// Ещё не открывался.
    Pending,
    /// Нашёл своё железо и отдаёт датчики.
    Active,
    /// На этой машине нет такого железа (или нет драйвера/библиотеки) — это нормально.
    NotApplicable,
    /// Отключён пользователем в настройках.
    DisabledByUser,
    /// Упал при открытии или отключён после серии сбоев при опросе.
    Failed,
}

public sealed record PawnModuleState(string Id, PawnModuleStatus Status, string Detail, int Sensors);

/// <summary>
/// Источник датчиков без LibreHardwareMonitor: собирает дерево из модулей PawnIO
/// (<see cref="IPawnSensorModule"/>). Сбой одного модуля не влияет на остальные;
/// модуль, упавший <see cref="MaxConsecutiveFailures"/> раз подряд, отключается до перезапуска.
/// </summary>
public sealed class PawnHardwareSource : IHardwareSource
{
    internal const int MaxConsecutiveFailures = 5;

    private sealed class Slot
    {
        public required IPawnSensorModule Module;
        public int Failures;
        public bool Disabled;
        public PawnModuleStatus Status = PawnModuleStatus.Pending;
        public string Detail = "";
    }

    private readonly List<Slot> _slots = new();
    private readonly HashSet<string> _disabledByUser;

    public string Kind => "pawn";
    public bool ElevatedRecommended => true;

    public PawnHardwareSource(IEnumerable<IPawnSensorModule> modules, IEnumerable<string>? disabledByUser = null)
    {
        _disabledByUser = new HashSet<string>(disabledByUser ?? [], StringComparer.OrdinalIgnoreCase);
        foreach (var m in modules) _slots.Add(new Slot { Module = m });
    }

    /// <summary>Все модули сборки с публичным конструктором без параметров, по алфавиту Id.</summary>
    public static PawnHardwareSource CreateDefault(IEnumerable<string>? disabledByUser = null) =>
        new(DiscoverModules(), disabledByUser);

    internal static IEnumerable<IPawnSensorModule> DiscoverModules() =>
        typeof(PawnHardwareSource).Assembly.GetTypes()
            .Where(t => typeof(IPawnSensorModule).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false }
                        && t.GetConstructor(Type.EmptyTypes) != null)
            .Select(t => (IPawnSensorModule)Activator.CreateInstance(t)!)
            .OrderBy(m => m.Id, StringComparer.Ordinal);

    /// <summary>Идентификаторы всех модулей сборки (без их запуска) — чтобы настройки могли перечислить их в любом режиме.</summary>
    public static IReadOnlyList<string> KnownModuleIds()
    {
        var modules = DiscoverModules().ToList();
        try { return modules.Select(m => m.Id).ToList(); }
        finally { foreach (var m in modules) { try { m.Dispose(); } catch { } } }
    }

    /// <summary>Поднимает модули. Возвращает id тех, что нашли своё железо.</summary>
    public IReadOnlyList<string> Open()
    {
        var opened = new List<string>();
        foreach (var slot in _slots)
        {
            var id = slot.Module.Id;
            if (_disabledByUser.Contains(id))
            {
                slot.Disabled = true;
                slot.Status = PawnModuleStatus.DisabledByUser;
                slot.Detail = "отключён в настройках";
                AppLog.Info($"pawn: модуль {id} отключён в настройках");
                continue;
            }
            try
            {
                var sw = Stopwatch.StartNew();
                if (slot.Module.TryOpen())
                {
                    opened.Add(id);
                    slot.Status = PawnModuleStatus.Active;
                    slot.Detail = $"поднят за {sw.ElapsedMilliseconds} мс";
                    AppLog.Info($"pawn: модуль {id} поднят за {sw.ElapsedMilliseconds} мс");
                }
                else
                {
                    slot.Disabled = true;
                    slot.Status = PawnModuleStatus.NotApplicable;
                    slot.Detail = "нет подходящего железа или драйвера";
                    AppLog.Debug($"pawn: модуль {id} — нет подходящего железа");
                }
            }
            catch (Exception ex)
            {
                slot.Disabled = true;
                slot.Status = PawnModuleStatus.Failed;
                slot.Detail = $"{ex.GetType().Name}: {ex.Message}";
                AppLog.Error($"pawn: модуль {id} не поднялся", ex);
            }
        }
        return opened;
    }

    public void Update()
    {
        foreach (var slot in _slots)
        {
            if (slot.Disabled) continue;
            try
            {
                slot.Module.Update();
                slot.Failures = 0;
            }
            catch (Exception ex)
            {
                if (++slot.Failures >= MaxConsecutiveFailures)
                {
                    slot.Disabled = true;
                    slot.Status = PawnModuleStatus.Failed;
                    slot.Detail = $"отключён после {slot.Failures} сбоев подряд: {ex.Message}";
                    AppLog.Error($"pawn: модуль {slot.Module.Id} отключён после {slot.Failures} сбоев подряд", ex);
                }
                else AppLog.Debug($"pawn: сбой Update у {slot.Module.Id}: {ex.Message}");
            }
        }
    }

    public IReadOnlyList<HardwareDto> EnumerateTree()
    {
        var tree = new List<HardwareDto>();
        foreach (var slot in _slots)
        {
            if (slot.Disabled) continue;
            try { tree.AddRange(slot.Module.Snapshot()); }
            catch (Exception ex) { AppLog.Error($"pawn: Snapshot у {slot.Module.Id}", ex); }
        }
        return tree;
    }

    /// <summary>Состояние каждого модуля (для окна настроек): статус, пояснение и число датчиков, которые он сейчас отдаёт.</summary>
    public IReadOnlyList<PawnModuleState> Modules()
    {
        var result = new List<PawnModuleState>();
        foreach (var slot in _slots)
        {
            int sensors = 0;
            if (slot.Status == PawnModuleStatus.Active && !slot.Disabled)
            {
                try { sensors = slot.Module.Snapshot().Sum(CountSensors); }
                catch { /* число датчиков — справочное */ }
            }
            result.Add(new PawnModuleState(slot.Module.Id, slot.Status, slot.Detail, sensors));
        }
        return result;
    }

    private static int CountSensors(HardwareDto hw) => hw.Sensors.Count + hw.SubHardware.Sum(CountSensors);

    /// <summary>Id модулей, отключённых из-за сбоев (для тестов и диагностики).</summary>
    internal IReadOnlyList<string> DisabledModules => _slots.Where(s => s.Disabled).Select(s => s.Module.Id).ToList();

    public void Dispose()
    {
        foreach (var slot in _slots)
        {
            try { slot.Module.Dispose(); } catch { }
        }
    }
}

/// <summary>Понятные названия модулей для окна настроек.</summary>
public static class PawnModuleCatalog
{
    private static readonly Dictionary<string, string> Titles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["intel-cpu"] = "Процессор Intel (температуры, мощность, частоты)",
        ["amd-zen-cpu"] = "Процессор AMD Ryzen / EPYC",
        ["superio"] = "Материнская плата: вентиляторы, напряжения, температуры (Super I/O)",
        ["storage"] = "Диски NVMe и SATA (SMART)",
        ["gpu-nvidia"] = "Видеокарта NVIDIA",
        ["gpu-amd"] = "Видеокарта AMD Radeon",
        ["gpu-intel"] = "Видеокарта Intel (Arc / встроенная)",
    };

    public static string TitleOf(string id) => Titles.TryGetValue(id, out var t) ? t : id;
}
