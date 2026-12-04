using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using SystemMonitor.Hardware;

namespace SystemMonitor.Services;

/// <summary>Найденный в сети SM-server (ответ <c>/api/v1/discover</c>).</summary>
public sealed record FoundSmServer(string Url, string Host, int Port, string Machine, string Server, string Version, bool AuthRequired);

/// <summary>Итог поиска: какие сети просмотрены, сколько адресов опрошено, кто найден (по возрастанию адреса).</summary>
public sealed record ScanResult(IReadOnlyList<string> Ranges, int Scanned, IReadOnlyList<FoundSmServer> Found, bool TimedOut);

/// <summary>Сеть IPv4: адрес сети (как число, старший байт — первый октет) и длина префикса.</summary>
public readonly record struct Ipv4Range(uint Network, int Prefix)
{
    public uint Mask => Prefix == 0 ? 0 : uint.MaxValue << (32 - Prefix);
    public uint Last => Network | ~Mask;
    public bool Contains(uint address) => (address & Mask) == Network;
    public override string ToString() => $"{LanScanner.ToIp(Network)}/{Prefix}";
}

/// <summary>Неверный запрос на поиск (порт, диапазон) или нечего искать: сообщение показывается пользователю как есть (HTTP 400).</summary>
public sealed class ScanRequestException(string message) : Exception(message);

/// <summary>Поиск уже идёт: одновременно допускается один (HTTP 409).</summary>
public sealed class ScanBusyException() : Exception("Поиск в сети уже идёт — дождитесь его окончания.");

/// <summary>
/// Ищет в локальной сети машины с SM-server: перебирает адреса своих подсетей (или заданного диапазона), на открытом порту
/// просит у сервера <c>/api/v1/discover</c> и принимает только настоящий ответ протокола SM.
///
/// Это единственное место приложения, которое само обращается к чужим адресам, поэтому ограничено жёстко: только частные
/// диапазоны (10/8, 172.16/12, 192.168/16, 100.64/10), не больше <see cref="MaxHosts"/> адресов за поиск, один поиск за раз,
/// без перенаправлений, без системного прокси, ответ читается с ограничением размера. Один неисправный хост поиск не ломает.
/// </summary>
public static class LanScanner
{
    public const int MaxHosts = 1024;
    public const int MinPrefix = 22;                 // самый большой допустимый заданный вручную диапазон — /22 (1024 адреса)
    internal const int MaxDiscoverBytes = 4 * 1024;
    internal static readonly TimeSpan ConnectTimeout = TimeSpan.FromMilliseconds(400);
    internal static readonly TimeSpan DiscoverTimeout = TimeSpan.FromSeconds(2);
    internal static readonly TimeSpan TotalDeadline = TimeSpan.FromSeconds(25);
    internal const int Concurrency = 64;

    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>Всё, что трогает сеть и систему; в тестах подменяется.</summary>
    public sealed class ScanEnvironment
    {
        /// Собственные IPv4-адреса интерфейсов (адрес, длина префикса).
        public Func<IReadOnlyList<(IPAddress Address, int Prefix)>> LocalInterfaces { get; init; } = ReadLocalInterfaces;
        /// Открыт ли порт (адрес, порт, отмена). Ошибки соединения — false; отмена — исключение.
        public Func<IPAddress, int, CancellationToken, Task<bool>> TcpProbe { get; init; } = TcpConnectAsync;
        public Func<HttpMessageHandler> CreateHandler { get; init; } = () =>
            new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, ConnectTimeout = DiscoverTimeout };
        public TimeSpan Deadline { get; init; } = TotalDeadline;
        public int MaxConcurrency { get; init; } = Concurrency;
    }

    // ---------- чистые функции ----------

    public static uint ToUInt(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
    }

    public static IPAddress ToIp(uint value) =>
        new([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);

    /// Частные диапазоны, которые разрешено перебирать: RFC1918 и CGNAT/Tailscale. Публичные адреса и link-local не сканируются никогда.
    public static bool IsScannable(uint address) =>
        (address & 0xFF000000) == 0x0A000000 ||         // 10.0.0.0/8
        (address & 0xFFF00000) == 0xAC100000 ||         // 172.16.0.0/12
        (address & 0xFFFF0000) == 0xC0A80000 ||         // 192.168.0.0/16
        (address & 0xFFC00000) == 0x64400000;           // 100.64.0.0/10

    /// <summary>
    /// Подсети, которые стоит просмотреть, по собственным адресам интерфейсов: только частные адреса; префикс короче /24
    /// (например /16 или /8) сужается до /24 вокруг адреса, длиннее (/26) остаётся как есть; /31 и /32 хостов для поиска не дают.
    /// </summary>
    public static IReadOnlyList<Ipv4Range> LocalRanges(IEnumerable<(IPAddress Address, int Prefix)> interfaces)
    {
        var result = new List<Ipv4Range>();
        foreach (var (address, prefix) in interfaces)
        {
            if (address.AddressFamily != AddressFamily.InterNetwork || prefix is < 8 or > 30) continue;
            var ip = ToUInt(address);
            if (!IsScannable(ip)) continue;
            var effective = Math.Max(prefix, 24);
            var mask = uint.MaxValue << (32 - effective);
            var range = new Ipv4Range(ip & mask, effective);
            if (result.Any(r => r.Contains(range.Network))) continue;        // та же или более широкая сеть уже есть
            result.RemoveAll(r => range.Contains(r.Network));                // новая шире уже добавленных
            result.Add(range);
        }
        return result.OrderBy(r => r.Network).ToList();
    }

    /// <summary>
    /// Адреса для опроса: без адреса сети и широковещательного (у /31 и /32 — все), без собственных адресов, без повторов,
    /// не больше <paramref name="cap"/> штук (диапазоны берутся по порядку).
    /// </summary>
    public static List<uint> Hosts(IEnumerable<Ipv4Range> ranges, ISet<uint> exclude, int cap = MaxHosts)
    {
        var result = new List<uint>();
        var seen = new HashSet<uint>();
        foreach (var range in ranges)
        {
            var first = range.Network;
            var last = range.Last;
            if (range.Prefix <= 30) { first++; last--; }
            for (var a = (long)first; a <= last; a++)
            {
                if (result.Count >= cap) return result;
                var ip = (uint)a;
                if (exclude.Contains(ip) || !seen.Add(ip)) continue;
                result.Add(ip);
            }
        }
        return result;
    }

    /// <summary>
    /// Разбор диапазона, заданного вручную: «a.b.c.d/n» (n от 22 до 32; адрес может быть любым внутри сети) или одиночный адрес.
    /// Только частные диапазоны: это защита от того, чтобы приложение стало сканером чужих сетей.
    /// </summary>
    public static bool TryParseRange(string? text, out Ipv4Range range, out string error)
    {
        range = default;
        error = "";
        var s = (text ?? "").Trim();
        if (s.Length == 0) { error = "Диапазон пуст."; return false; }
        var parts = s.Split('/');
        if (parts.Length > 2 || !IPAddress.TryParse(parts[0], out var ip) || ip.AddressFamily != AddressFamily.InterNetwork ||
            parts[0].Count(c => c == '.') != 3)
        {
            error = "Диапазон должен быть вида 192.168.2.0/24 (IPv4 с длиной префикса).";
            return false;
        }
        var prefix = 32;
        if (parts.Length == 2 && (!int.TryParse(parts[1], out prefix) || prefix < 0 || prefix > 32))
        {
            error = "Длина префикса диапазона — число от 22 до 32.";
            return false;
        }
        if (prefix < MinPrefix)
        {
            error = $"Диапазон слишком большой: допустимо не больше /{MinPrefix} (до {MaxHosts} адресов).";
            return false;
        }
        var address = ToUInt(ip);
        if (!IsScannable(address))
        {
            error = "Искать можно только в частных сетях: 10.x.x.x, 172.16–31.x.x, 192.168.x.x, 100.64–127.x.x.";
            return false;
        }
        range = new Ipv4Range(address & (prefix == 0 ? 0 : uint.MaxValue << (32 - prefix)), prefix);
        return true;
    }

    public static bool TryParsePort(int? port, out int value, out string error)
    {
        value = port ?? SmProtocol.DefaultPort;
        error = "";
        if (value is >= 1 and <= 65535) return true;
        error = "Порт — число от 1 до 65535.";
        return false;
    }

    /// Строка от чужого сервера в безопасный для показа вид: без управляющих символов, обрезана.
    internal static string Clean(string? text, int max)
    {
        var sb = new StringBuilder();
        foreach (var c in text ?? "")
            if (!char.IsControl(c)) sb.Append(c);
        var s = sb.ToString().Trim();
        return s.Length <= max ? s : s[..max];
    }

    // ---------- поиск ----------

    /// <summary>Ищет SM-server. <paramref name="port"/> по умолчанию 8086, <paramref name="range"/> по умолчанию — подсети этой машины.</summary>
    /// <exception cref="ScanRequestException">неверный порт или диапазон, либо нет подходящей сети</exception>
    /// <exception cref="ScanBusyException">другой поиск ещё не закончился</exception>
    public static async Task<ScanResult> ScanAsync(int? port, string? range, CancellationToken ct, ScanEnvironment? env = null)
    {
        env ??= new ScanEnvironment();
        if (!TryParsePort(port, out var scanPort, out var portError)) throw new ScanRequestException(portError);
        Ipv4Range? custom = null;
        if (!string.IsNullOrWhiteSpace(range))
        {
            if (!TryParseRange(range, out var parsed, out var rangeError)) throw new ScanRequestException(rangeError);
            custom = parsed;
        }

        if (!await Gate.WaitAsync(0, CancellationToken.None)) throw new ScanBusyException();
        try
        {
            var locals = env.LocalInterfaces();
            var ranges = custom is { } c ? new List<Ipv4Range> { c } : LocalRanges(locals).ToList();
            if (ranges.Count == 0)
                throw new ScanRequestException("Не найдено ни одной частной сети IPv4 для поиска. Укажите диапазон вручную, например 192.168.1.0/24.");

            var own = locals.Select(l => ToUInt(l.Address)).ToHashSet();
            var hosts = Hosts(ranges, own);
            var found = new ConcurrentBag<FoundSmServer>();

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(env.Deadline);
            using var http = new HttpClient(env.CreateHandler(), disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("SystemMonitor/2.x");
            using var slots = new SemaphoreSlim(Math.Max(1, env.MaxConcurrency));

            var tasks = hosts.Select(async host =>
            {
                var acquired = false;
                try
                {
                    await slots.WaitAsync(deadline.Token);
                    acquired = true;
                    var ip = ToIp(host);
                    if (!await env.TcpProbe(ip, scanPort, deadline.Token)) return;
                    var server = await DiscoverAsync(http, ip, scanPort, deadline.Token);
                    if (server != null) found.Add(server);
                }
                catch (OperationCanceledException) { /* срок вышел или поиск отменён: итог разберём ниже */ }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // неисправный хост не должен ломать весь поиск
                    AppLog.Debug($"поиск SM-server: {ToIp(host)}:{scanPort} — {ex.GetType().Name}: {ex.Message}");
                }
                finally
                {
                    if (acquired) slots.Release();
                }
            }).ToList();
            await Task.WhenAll(tasks);

            ct.ThrowIfCancellationRequested();       // отменил сам вызывающий — частичный результат не нужен
            var ordered = found.OrderBy(f => ToUInt(IPAddress.Parse(f.Host))).ToList();
            return new ScanResult(ranges.Select(r => r.ToString()).ToList(), hosts.Count, ordered, TimedOut: deadline.IsCancellationRequested);
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Спрашивает у одного адреса <c>/api/v1/discover</c>. Всё, что не похоже на SM-server протокола v1, — null.</summary>
    internal static async Task<FoundSmServer?> DiscoverAsync(HttpClient http, IPAddress ip, int port, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(DiscoverTimeout);
        var host = ip.ToString();
        try
        {
            using var response = await http.GetAsync($"http://{host}:{port}{SmProtocol.DiscoverPath}", HttpCompletionOption.ResponseHeadersRead, cts.Token);
            if (!response.IsSuccessStatusCode) return null;
            var d = await RemoteSmSource.ReadJsonAsync<SmDiscover>(response, MaxDiscoverBytes, cts.Token);
            if (d == null || d.Protocol != SmProtocol.Version || !SmProtocol.IsServerId(d.Server)) return null;
            var machine = Clean(d.Machine, 64);
            return new FoundSmServer(
                Url: $"http://{host}:{port}",
                Host: host,
                Port: port,
                Machine: machine.Length > 0 ? machine : host,
                Server: Clean(d.Server, 32),
                Version: Clean(d.Version, 32),
                AuthRequired: d.AuthRequired);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;           // этот хост не ответил за отведённое время
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or InvalidOperationException
                                       or IOException or NotSupportedException or RemoteSmSource.SmRemoteException)
        {
            return null;
        }
    }

    // ---------- настоящая сеть ----------

    private static IReadOnlyList<(IPAddress Address, int Prefix)> ReadLocalInterfaces()
    {
        var list = new List<(IPAddress, int)>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                    if (unicast.Address.AddressFamily == AddressFamily.InterNetwork)
                        list.Add((unicast.Address, unicast.PrefixLength));
            }
        }
        catch (NetworkInformationException ex)
        {
            AppLog.Warn($"поиск SM-server: не удалось прочитать сетевые интерфейсы: {ex.Message}");
        }
        return list;
    }

    private static async Task<bool> TcpConnectAsync(IPAddress ip, int port, CancellationToken ct)
    {
        using var client = new TcpClient(AddressFamily.InterNetwork);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(ConnectTimeout);
        try
        {
            await client.ConnectAsync(ip, port, cts.Token);
            return true;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return false;          // порт не ответил за 400 мс — считаем закрытым
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
