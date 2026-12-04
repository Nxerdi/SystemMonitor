using SystemMonitor.Models;

namespace SystemMonitor.Monitoring;

/// <summary>Одна метрика снапшота: ключ истории, человеческая подпись, единица, текущее значение.</summary>
public readonly record struct MetricInfo(string Key, string Label, string Unit, double? Value);

/// <summary>
/// Единственное место, где снапшот раскладывается на плоские метрики <c>cpu.temperature</c>,
/// <c>gpu0.hotspot</c>, <c>storage.&lt;id&gt;.temperature</c>, <c>net.&lt;id&gt;.upload</c>…
/// Ключи те же, что уходят в историю и в графики фронтенда — история, алерты и каталог
/// выбора метрики берут их отсюда, чтобы список не разъезжался.
/// </summary>
public static class MetricKeys
{
    /// Полный список метрик снапшота — в порядке отображения.
    public static List<MetricInfo> Catalog(SystemSnapshot snap)
    {
        var list = new List<MetricInfo>(32);
        void Add(string key, string label, double? value) => list.Add(new MetricInfo(key, label, Units.ForMetricKey(key), value));

        if (snap.Cpu is { } cpu)
        {
            Add("cpu.temperature", "CPU — температура", cpu.Temperature);
            Add("cpu.load", "CPU — загрузка", cpu.Load);
            Add("cpu.p_core_load", "CPU — загрузка P-ядер", cpu.PCoreLoad);
            Add("cpu.e_core_load", "CPU — загрузка E-ядер", cpu.ECoreLoad);
            Add("cpu.power", "CPU — мощность", cpu.Power);
        }

        foreach (var g in snap.Gpus)
        {
            var prefix = $"gpu{g.Index}";
            var name = string.IsNullOrWhiteSpace(g.Name) ? prefix.ToUpperInvariant() : g.Name;
            Add($"{prefix}.temperature", $"{name} — температура", g.Temperature);
            Add($"{prefix}.hotspot", $"{name} — Hot Spot", g.Hotspot);
            Add($"{prefix}.load", $"{name} — загрузка", g.Load);
            Add($"{prefix}.memory_load", $"{name} — загрузка VRAM", g.MemoryLoad);
        }

        if (snap.Memory is { } mem)
            Add("memory.load", "RAM — загрузка", mem.Load);

        foreach (var st in snap.Storage)
        {
            var name = string.IsNullOrWhiteSpace(st.Model) ? st.Id : st.Model;
            Add($"storage.{st.Id}.temperature", $"{name} — температура", st.Temperature);
        }

        if (snap.Network.Count > 0)
        {
            double? up = null, down = null;
            foreach (var nic in snap.Network)
            {
                var name = string.IsNullOrWhiteSpace(nic.Name) ? nic.Id : nic.Name;
                Add($"net.{nic.Id}.upload", $"{name} — передача", nic.UploadBytesSec);
                Add($"net.{nic.Id}.download", $"{name} — приём", nic.DownloadBytesSec);
                if (snap.Source == "openwrt" && nic.Id != "wan") continue;
                if (nic.UploadBytesSec is { } u) up = (up ?? 0) + u;
                if (nic.DownloadBytesSec is { } d) down = (down ?? 0) + d;
            }
            Add("net.upload", "Сеть — передача (всего)", up);
            Add("net.download", "Сеть — приём (всего)", down);
        }

        return list;
    }

    /// Ключ → значение; пары в том же порядке, в каком их пишет история.
    public static IEnumerable<(string Key, double? Value)> Flatten(SystemSnapshot snap)
    {
        foreach (var m in Catalog(snap)) yield return (m.Key, m.Value);
    }

    /// Словарь для многократного чтения по ключу за один тик.
    public static Dictionary<string, double?> Values(SystemSnapshot snap)
    {
        var map = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in Flatten(snap)) map[key] = value;
        return map;
    }

    /// Значение одной метрики; null — метрики нет в снапшоте или сенсор молчит.
    public static double? Read(SystemSnapshot snap, string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        foreach (var (k, v) in Flatten(snap))
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) return v;
        return null;
    }

    /// Подпись метрики; для незнакомого ключа — сам ключ (железо могло исчезнуть).
    public static string Label(SystemSnapshot snap, string key)
    {
        foreach (var m in Catalog(snap))
            if (string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase)) return m.Label;
        return key;
    }
}
