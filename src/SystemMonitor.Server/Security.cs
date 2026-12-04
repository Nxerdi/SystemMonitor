using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace SystemMonitor.Server;

/// <summary>Белый список сетей (CIDR). Петлевой адрес разрешён всегда; неизвестный адрес (тестовый хост) — тоже.</summary>
public sealed class NetworkFilter
{
    /// Частные и служебные диапазоны, откуда в локальной сети приходят клиенты: RFC1918, link-local, CGNAT/Tailscale, ULA IPv6.
    public static readonly string[] PrivateNetworks =
    [
        "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "169.254.0.0/16", "100.64.0.0/10", "fc00::/7", "fe80::/10"
    ];

    private readonly List<(byte[] Network, int Prefix)> _rules = new();

    public NetworkFilter(IEnumerable<string> cidrs)
    {
        foreach (var raw in cidrs)
        {
            var rule = TryParse(raw);
            if (rule != null) _rules.Add(rule.Value);
        }
    }

    /// <summary>Строки, которые не удалось разобрать (чтобы сообщить об опечатке в конфиге, а не молча закрыть доступ).</summary>
    public static IReadOnlyList<string> Invalid(IEnumerable<string> cidrs) =>
        cidrs.Where(c => TryParse(c) == null).ToList();

    public bool IsAllowed(IPAddress? address)
    {
        if (address == null) return true;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        var bytes = address.GetAddressBytes();
        foreach (var (network, prefix) in _rules)
            if (network.Length == bytes.Length && Matches(bytes, network, prefix)) return true;
        return false;
    }

    private static bool Matches(byte[] address, byte[] network, int prefix)
    {
        var full = prefix / 8;
        for (var i = 0; i < full; i++)
            if (address[i] != network[i]) return false;
        var rest = prefix % 8;
        if (rest == 0) return true;
        var mask = (byte)(0xFF << (8 - rest));
        return (address[full] & mask) == (network[full] & mask);
    }

    private static (byte[] Network, int Prefix)? TryParse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var parts = raw.Trim().Split('/');
        if (parts.Length > 2 || !IPAddress.TryParse(parts[0], out var ip)) return null;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var bits = ip.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
        var prefix = bits;
        if (parts.Length == 2 && (!int.TryParse(parts[1], out prefix) || prefix < 0 || prefix > bits)) return null;
        return (ip.GetAddressBytes(), prefix);
    }
}

public static class TokenAuth
{
    /// <summary>Сравнение за постоянное время: по длине и по префиксу токен подобрать нельзя.</summary>
    public static bool Matches(string? provided, string expected)
    {
        if (string.IsNullOrEmpty(provided) || string.IsNullOrEmpty(expected)) return false;
        var a = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        var b = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    /// <summary>Значение заголовка <c>Authorization: Bearer xxx</c> (схема без учёта регистра) или null.</summary>
    public static string? ParseBearer(string? header)
    {
        if (string.IsNullOrWhiteSpace(header)) return null;
        const string scheme = "Bearer ";
        return header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase) ? header[scheme.Length..].Trim() : null;
    }
}

/// <summary>
/// Блокировка подбора токена: после N неудач с одного адреса за окно времени запросы отклоняются (429).
/// Попытка резервируется ДО проверки токена (иначе пачка параллельных запросов успевала пройти проверку, пока первая
/// неудача ещё не записана); успех снимает только свой резерв, а не всю историю адреса — сосед по NAT с верным токеном
/// не «обнуляет» перебор. Адреса IPv6 считаются по /64: хост со своим префиксом иначе менял бы адрес на каждые 9 попыток.
/// Память ограничена: ключей не больше <see cref="MaxKeys"/>.
/// </summary>
public sealed class AuthThrottle
{
    internal const int MaxKeys = 10_000;
    private static readonly TimeSpan PurgeEvery = TimeSpan.FromSeconds(5);

    private readonly int _maxFailures;
    private readonly TimeSpan _window;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _gate = new();
    private readonly Dictionary<string, List<DateTimeOffset>> _failures = new();
    private DateTimeOffset _lastPurge = DateTimeOffset.MinValue;

    public AuthThrottle(int maxFailures = 10, TimeSpan? window = null, Func<DateTimeOffset>? clock = null)
    {
        _maxFailures = maxFailures;
        _window = window ?? TimeSpan.FromMinutes(1);
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Ключ, по которому считаются неудачи: IPv4 как есть, IPv6 — сеть /64, неизвестный адрес — «local».</summary>
    public static string KeyFor(IPAddress? ip)
    {
        if (ip == null) return "local";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily != AddressFamily.InterNetworkV6) return ip.ToString();
        var bytes = ip.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }

    public int Count { get { lock (_gate) return _failures.Count; } }

    /// <summary>Заблокирован ли адрес прямо сейчас (без резервирования попытки).</summary>
    public bool IsBlocked(string key)
    {
        lock (_gate)
        {
            if (!_failures.TryGetValue(key, out var list)) return false;
            Trim(list);
            return list.Count >= _maxFailures;
        }
    }

    /// <summary>false — адрес заблокирован, токен проверять нельзя. true — попытка зарезервирована как неудача.</summary>
    public bool TryBegin(string key)
    {
        lock (_gate)
        {
            var list = GetOrAdd(key);
            Trim(list);
            if (list.Count >= _maxFailures) return false;
            list.Add(_clock());
            EnforceCapacity();
            return true;
        }
    }

    /// <summary>Отдельная неудача без резервирования (для проверок, которые не шли через <see cref="TryBegin"/>).</summary>
    public void Failure(string key)
    {
        lock (_gate)
        {
            var list = GetOrAdd(key);
            Trim(list);
            list.Add(_clock());
            EnforceCapacity();
        }
    }

    /// <summary>Токен верный: снимает резерв последней попытки. Накопленные ранее неудачи остаются до конца окна.</summary>
    public void Success(string key)
    {
        lock (_gate)
        {
            if (!_failures.TryGetValue(key, out var list)) return;
            if (list.Count > 0) list.RemoveAt(list.Count - 1);
            if (list.Count == 0) _failures.Remove(key);
        }
    }

    private List<DateTimeOffset> GetOrAdd(string key)
    {
        if (!_failures.TryGetValue(key, out var list)) _failures[key] = list = new List<DateTimeOffset>();
        return list;
    }

    private void Trim(List<DateTimeOffset> list)
    {
        var cutoff = _clock() - _window;
        list.RemoveAll(t => t < cutoff);
    }

    private void EnforceCapacity()
    {
        if (_failures.Count <= MaxKeys) return;
        var now = _clock();
        if (now - _lastPurge >= PurgeEvery)
        {
            _lastPurge = now;
            foreach (var key in _failures.Keys.ToList())
            {
                Trim(_failures[key]);
                if (_failures[key].Count == 0) _failures.Remove(key);
            }
        }
        // всё ещё слишком много свежих адресов (перебор с множества адресов): вытесняем самые давние
        while (_failures.Count > MaxKeys)
        {
            var oldest = _failures.MinBy(kv => kv.Value.Count == 0 ? DateTimeOffset.MinValue : kv.Value[^1]).Key;
            _failures.Remove(oldest);
        }
    }
}
