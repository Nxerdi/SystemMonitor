using System.Text.Json;

namespace SystemMonitor.Hardware.Native.Tuning;

public sealed class GpuTuningController : IDisposable
{
    private readonly IGpuTuningBackend _backend;
    private readonly string _path;
    private readonly object _gate = new();
    private readonly Func<DateTimeOffset> _now;
    private readonly System.Threading.Timer? _timer;
    private TuningStorage _store;
    private Trial? _trial;
    private readonly Dictionary<string, TuningSettings> _active = [];
    private readonly List<string> _events = [];
    private bool _disposed;
    private bool _recovered;
    private readonly string? _storageError;
    private string _message = "Настройки карты ещё не изменялись.";

    public sealed class TuningStorage
    {
        public List<TuningProfile> Profiles { get; set; } = [];
        public Dictionary<string, string> Autostart { get; set; } = [];
        public Dictionary<string, TuningDevice> Recovery { get; set; } = [];
        public bool PendingTrial { get; set; }
    }
    private sealed record Trial(string Id, string GpuId, DateTimeOffset Expires, TuningDevice Before, TuningSettings? PreviousActive);

    public GpuTuningController(IGpuTuningBackend backend, string path, Func<DateTimeOffset>? now = null, bool timer = true)
    {
        _backend = backend; _path = path; _now = now ?? (() => DateTimeOffset.UtcNow);
        // Invalid recovery data must not be silently overwritten or trigger an automatic profile.
        try
        {
            _store = File.Exists(path) ? JsonSerializer.Deserialize<TuningStorage>(File.ReadAllText(path), TuningJson.Options)
                ?? throw new InvalidOperationException("Повреждён файл GPU-профилей.") : new();
            if (_store.Profiles is null || _store.Autostart is null || _store.Recovery is null) throw new InvalidOperationException("Неполный файл GPU-профилей.");
        }
        catch (Exception ex)
        {
            _store = new();
            _storageError = "Управление отключено: не удалось прочитать GPU-профили. Исходный файл сохранён. " + ex.Message;
        }
        if (timer) _timer = new System.Threading.Timer(_ => Tick(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
    }
    private void Save()
    {
        if (_storageError is not null) throw new InvalidOperationException(_storageError);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        string temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_store, TuningJson.Options));
        File.Move(temp, _path, true);
    }
    private void Event(string message)
    {
        _message = message;
        _events.Insert(0, $"{_now():O} {message}");
        if (_events.Count > 30) _events.RemoveAt(_events.Count - 1);
    }
    private List<TuningDevice> Read() => _backend.Read().ToList();
    private void Recover()
    {
        if (_recovered) return;
        _recovered = true;
        bool pending = _store.PendingTrial;
        bool hadRecovery = _store.Recovery.Count > 0;
        if (_store.Recovery.Count > 0)
        {
            // A different controller must never race Afterburner, including on startup.
            if (_backend.Conflict is not null) { _recovered = false; return; }
            Read();
            foreach (var (id, before) in _store.Recovery.ToArray())
            {
                try { _backend.Restore(id, before); _store.Recovery.Remove(id); Event("Восстановлены настройки GPU после предыдущего запуска."); }
                catch (Exception ex) { Event("Восстановление GPU не завершено: " + ex.Message); }
            }
        }
        bool hadAutostart = _store.Autostart.Count > 0;
        if (hadAutostart) { _store.Autostart.Clear(); Event("Автоприменение отключено. Профили применяются вручную."); }
        _store.PendingTrial = false;
        if (hadRecovery || pending || hadAutostart) Save();
    }
    public TuningView Execute(TuningCommand command)
    {
        lock (_gate)
        {
            try
            {
                if (_storageError is not null) return View(_storageError);
                Recover();
                switch (command.Operation)
                {
                    case "state": break;
                    case "apply":
                        BeginApply(command.GpuId, command.Settings ?? throw new ArgumentException("Нет настроек.")); break;
                    case "confirm":
                        if (_trial is null || _trial.Id != command.TrialId) throw new ArgumentException("Испытание завершено или изменилось. Обновите состояние.");
                        if (_now() >= _trial.Expires) { CancelTrial(); throw new InvalidOperationException("Время подтверждения истекло. Настройки возвращены."); }
                        var tested = Read().Single(d => d.Id == _trial.GpuId);
                        if (tested.Temperature is null || (tested.Temperature >= _active[_trial.GpuId].TemperatureLimit && !PowerReduction(_store.Recovery[_trial.GpuId], _active[_trial.GpuId])))
                            throw new InvalidOperationException("Сначала дождитесь безопасной температуры карты.");
                        _trial = null; _store.PendingTrial = false; Save(); Event("Настройки подтверждены. Температурная защита активна."); break;
                    case "cancel":
                        if (_trial is null || _trial.Id != command.TrialId) throw new ArgumentException("Испытание уже завершено.");
                        CancelTrial(); break;
                    case "restore":
                        if (_trial is not null) throw new InvalidOperationException("Сначала завершите текущее испытание.");
                        RestoreOriginal(command.GpuId); break;
                    case "save_profile":
                        if (_trial is not null) throw new InvalidOperationException("Сначала подтвердите настройки.");
                        if (!_active.TryGetValue(command.GpuId, out var settings)) throw new InvalidOperationException("Сохранить можно только применённые и подтверждённые настройки.");
                        var name = command.Name.Trim();
                        if (name.Length is < 1 or > 60) throw new ArgumentException("Название профиля: от 1 до 60 символов.");
                        var old = _store.Profiles.FirstOrDefault(p => p.GpuId == command.GpuId && p.Name == name);
                        if (old is not null) _store.Profiles.Remove(old);
                        if (_store.Profiles.Count >= 100) throw new ArgumentException("Достигнут предел 100 профилей.");
                        _store.Profiles.Add(new(old?.Id ?? Guid.NewGuid().ToString("N"), command.GpuId, name, settings));
                        Save(); Event($"Профиль «{name}» сохранён."); break;
                    case "delete_profile":
                        var profile = _store.Profiles.SingleOrDefault(p => p.Id == command.ProfileId) ?? throw new ArgumentException("Профиль не найден.");
                        _store.Profiles.Remove(profile);
                        if (_store.Autostart.GetValueOrDefault(profile.GpuId) == profile.Id) _store.Autostart.Remove(profile.GpuId);
                        Save(); break;
                    case "autostart":
                        if (_trial is not null) throw new InvalidOperationException("Сначала завершите испытание.");
                        if (command.Autostart) throw new InvalidOperationException("Профили GPU применяются вручную.");
                        if (_store.Autostart.Remove(command.GpuId)) Save();
                        break;
                    default: throw new ArgumentException("Неизвестная команда GPU.");
                }
                return View();
            }
            catch (Exception ex) { return View(ex.Message); }
        }
    }
    private TuningView View(string? error = null)
    {
        List<TuningDevice> devices;
        try { devices = Read(); } catch (Exception ex) { devices = []; error ??= ex.Message; }
        return new TuningView { Ok = error is null, Error = error, Devices = devices.Select(d => d with { VfTable = null }).ToList(), Elevated = _backend.Elevated,
            Conflict = _backend.Conflict, Profiles = _store.Profiles.ToList(), Autostart = new(_store.Autostart),
            Active = new(_active), TrialId = _trial?.Id, TrialGpuId = _trial?.GpuId, TrialExpires = _trial?.Expires,
            Message = _message, Events = _events.ToList(), Recovery = _store.Recovery.Keys.ToList() };
    }
    public static void Validate(TuningDevice d, TuningSettings s)
    {
        static void Range(int? value, TuningRange? range, string name)
        {
            if (value is null) return;
            if (range is null) throw new ArgumentException($"{name}: настройка не поддерживается.");
            if (value < range.Min || value > range.Max) throw new ArgumentException($"{name}: допустимо {range.Min}…{range.Max}.");
        }
        Range(s.PowerWatts, d.PowerRange, "Мощность"); Range(s.CoreOffsetMhz, d.CoreRange, "Ядро"); Range(s.MemoryOffsetMhz, d.MemoryRange, "Память");
        if (s.FanCurve is null) throw new ArgumentException("Не задана кривая вентилятора.");
        if (s.VfCurve is not null)
        {
            if (s.CoreOffsetMhz is not null) throw new ArgumentException("Редактор V/F и общее смещение ядра не применяются одновременно.");
            if (d.VfCurve is null || d.VfTable is null || d.PciBus is null) throw new ArgumentException("Редактор V/F не поддерживается этой картой/драйвером.");
            NvidiaVfCurve.Validate(d.VfCurve, s.VfCurve);
        }
        if (s.TemperatureLimit is < 50 or > 85) throw new ArgumentException("Порог защиты: 50…85 °C.");
        if (s.FanMode is not ("auto" or "manual" or "curve" or "unavailable")) throw new ArgumentException("Неизвестный режим вентилятора.");
        if (s.FanMode == "unavailable" && d.FanRange is not null) throw new ArgumentException("Выберите режим вентилятора.");
        if (s.FanMode is "manual" or "curve")
        {
            if (s.FanMode == "manual") Range(s.FanPercent, d.FanRange, "Вентилятор");
            if (s.FanMode == "curve")
            {
                if (s.FanCurve is null || s.FanCurve.Count is < 2 or > 8) throw new ArgumentException("Кривая: от 2 до 8 точек.");
                for (int i = 0; i < s.FanCurve.Count; i++)
                {
                    var point = s.FanCurve[i]; Range(point.Percent, d.FanRange, "Кривая вентилятора");
                    if (point.Temperature is < 20 or > 85 || (i > 0 && (point.Temperature <= s.FanCurve[i - 1].Temperature || point.Percent < s.FanCurve[i - 1].Percent)))
                        throw new ArgumentException("Температуры кривой должны возрастать, скорость — не уменьшаться.");
                }
            }
        }
        if (d.Temperature is null || !double.IsFinite(d.Temperature.Value) || (d.Temperature >= s.TemperatureLimit && !PowerReduction(d, s))) throw new InvalidOperationException("Нет показания температуры или достигнут порог защиты. При перегреве разрешено только снижение мощности без изменения частот и охлаждения.");
    }
    public static bool PowerReduction(TuningDevice d, TuningSettings s) =>
        s.PowerWatts is int watts && d.Current.PowerWatts is int before && watts < before &&
        s.CoreOffsetMhz == d.Current.CoreOffsetMhz && s.MemoryOffsetMhz == d.Current.MemoryOffsetMhz &&
        s.VfCurve is null && s.FanMode == d.Current.FanMode && s.FanMode is "auto" or "unavailable";
    public static int CurveSpeed(IReadOnlyList<FanPoint> points, double temperature)
    {
        if (temperature <= points[0].Temperature) return points[0].Percent;
        for (int i = 1; i < points.Count; i++)
            if (temperature <= points[i].Temperature)
            {
                var a = points[i - 1]; var b = points[i];
                return (int)Math.Round(a.Percent + (b.Percent - a.Percent) * (temperature - a.Temperature) / (b.Temperature - a.Temperature));
            }
        return points[^1].Percent;
    }
    private void BeginApply(string id, TuningSettings settings)
    {
        if (_trial is not null) throw new InvalidOperationException("Сначала подтвердите или отмените текущее испытание.");
        if (_store.Recovery.Keys.Any(key => !_active.ContainsKey(key))) throw new InvalidOperationException("Сначала восстановите настройки после незавершённого отката.");
        if (!_backend.Elevated) throw new InvalidOperationException("Запустите System Monitor с правами администратора.");
        if (_backend.Conflict is { } conflict) throw new InvalidOperationException(conflict);
        var device = Read().SingleOrDefault(d => d.Id == id) ?? throw new ArgumentException("Карта не найдена.");
        Validate(device, settings);
        _active.TryGetValue(id, out var previous);
        _store.Recovery.TryAdd(id, device);
        _store.PendingTrial = true;
        Save(); // Must succeed before the first hardware write.
        try
        {
            var applied = settings.FanMode == "curve" ? settings with { FanPercent = CurveSpeed(settings.FanCurve, device.Temperature!.Value) } : settings;
            _backend.Apply(id, applied);
            _active[id] = settings;
            _trial = new(Guid.NewGuid().ToString("N"), id, _now().AddSeconds(60), device, previous);
            Event("Пробное применение: подтвердите в течение 60 секунд.");
        }
        catch (Exception applyError)
        {
            try { _backend.Restore(id, device); if (previous is null) _store.Recovery.Remove(id); }
            catch (Exception restoreError) { Event("ОТКАТ НЕ ЗАВЕРШЁН: " + restoreError.Message); throw new InvalidOperationException(applyError.Message + " Откат не завершён: " + restoreError.Message); }
            _store.PendingTrial = false; Save();
            throw new InvalidOperationException(applyError.Message + " Предыдущие настройки восстановлены.");
        }
    }
    private void CancelTrial()
    {
        var trial = _trial!;
        _backend.Restore(trial.GpuId, trial.Before);
        if (trial.PreviousActive is null) { _active.Remove(trial.GpuId); _store.Recovery.Remove(trial.GpuId); }
        else _active[trial.GpuId] = trial.PreviousActive;
        _trial = null; _store.PendingTrial = false; Save(); Event("Испытание отменено. Предыдущие настройки восстановлены.");
    }
    private void RestoreOriginal(string id)
    {
        if (!_store.Recovery.TryGetValue(id, out var before)) throw new ArgumentException("Нет сохранённого состояния для возврата.");
        _backend.Restore(id, before); _active.Remove(id); _store.Recovery.Remove(id); _store.Autostart.Remove(id);
        if (_trial?.GpuId == id) { _trial = null; _store.PendingTrial = false; }
        Save(); Event("Возвращены настройки до включения аддона. Автоприменение отключено.");
    }
    public void Tick()
    {
        lock (_gate)
        {
            if (_disposed || _storageError is not null) return;
            try
            {
                Recover();
                if (_backend.Conflict is null)
                    foreach (var id in _store.Recovery.Keys.Where(id => !_active.ContainsKey(id)).ToArray())
                        RestoreOriginal(id);
                if (_trial is not null && _now() >= _trial.Expires) CancelTrial();
                if (_active.Count == 0) return;
                var devices = Read();
                foreach (var (id, settings) in _active.ToArray())
                {
                    var device = devices.SingleOrDefault(d => d.Id == id);
                    // Reverting a power-only reduction on heat would raise power and worsen overheating.
                    bool reducedPower = _store.Recovery.TryGetValue(id, out var before) && PowerReduction(before, settings);
                    if (_backend.Conflict is not null || device?.Temperature is null || (device.Temperature >= settings.TemperatureLimit && !reducedPower))
                    {
                        RestoreOriginal(id); Event("Защита GPU: профиль отключён, исходные настройки восстановлены.");
                    }
                    else if (settings.FanMode == "curve")
                    {
                        var target = CurveSpeed(settings.FanCurve, device.Temperature.Value);
                        if (device.Fans.Any(f => f.Mode != "manual" || Math.Abs(f.Percent - target) >= 2))
                            _backend.Apply(id, settings with { FanPercent = target });
                    }
                }
            }
            catch (Exception ex)
            {
                Event("Ошибка защиты/восстановления: " + ex.Message);
                // Preserve the on-disk recovery journal and retry on the next tick.
                foreach (var id in _active.Keys.ToArray())
                    try { RestoreOriginal(id); } catch (Exception restore) { Event("ОТКАТ НЕ ЗАВЕРШЁН: " + restore.Message); }
            }
        }
    }
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true; _timer?.Dispose();
            foreach (var (id, before) in _store.Recovery.ToArray())
                try { _backend.Restore(id, before); _store.Recovery.Remove(id); } catch { }
            _store.PendingTrial = false;
            if (_storageError is null) try { Save(); } catch { }
            _backend.Dispose();
        }
    }
}
