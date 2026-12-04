using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SystemMonitor.Hardware.Native.Tuning;

namespace SystemMonitor.Services;

/// <summary>Local controller and signed remote transport. Keys are origin-bound and protected by DPAPI on Windows or file permissions on Linux.</summary>
public sealed class GpuControlService : IDisposable
{
    private readonly RemoteManagerService _remotes;
    private readonly string _pairPath;
    private readonly object _pairGate = new();
    private readonly GpuTuningController _local;
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(15) };
    private sealed record Pairing(string Origin, string Secret);
    public GpuControlService(RemoteManagerService remotes, RuntimeInfo runtime)
    {
        _remotes = remotes;
        string dir = Path.GetDirectoryName(Path.GetFullPath(runtime.ConfigPath))!;
        _pairPath = Path.Combine(dir, "gpu-pairings.json");
        _local = new(new NvmlTuningBackend(), Path.Combine(dir, "gpu-profiles.json"));
    }
    private Dictionary<string, Pairing> LoadPairs() => File.Exists(_pairPath)
        ? JsonSerializer.Deserialize<Dictionary<string, Pairing>>(File.ReadAllText(_pairPath)) ?? [] : [];
    private static string Origin(string url)
    {
        var uri = new Uri(url);
        if (uri.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(uri.UserInfo)) throw new ArgumentException("Некорректный адрес сервера.");
        return uri.GetLeftPart(UriPartial.Authority);
    }
    public async Task<TuningView> Execute(string tab, TuningCommand command, CancellationToken ct)
    {
        if (tab == "local") return _local.Execute(command);
        try
        {
            if (_remotes.KindOf(tab) != "sm") throw new ArgumentException("Для управления нужен SM-server 1.2.0 или новее.");
            string url = _remotes.UrlOf(tab) ?? throw new ArgumentException("Компьютер удалён из списка.");
            Pairing? pairing;
            lock (_pairGate) pairing = LoadPairs().GetValueOrDefault(tab);
            if (pairing is null || pairing.Origin != Origin(url)) throw new InvalidOperationException("Сначала подключите управление ключом сопряжения.");
            string key = WindowsSecret.Unprotect(pairing.Secret);
            return await Send(url, key, command, ct);
        }
        catch (Exception ex) { return new TuningView { Ok = false, Error = ex is TaskCanceledException ? "Сервер не ответил. Проверьте состояние: команда могла быть выполнена, испытание отменится по таймеру." : ex.Message }; }
    }
    public async Task<TuningView> Pair(string tab, string key, CancellationToken ct)
    {
        if (tab == "local" || _remotes.KindOf(tab) != "sm" || !TuningSignature.ValidKey(key))
            return new TuningView { Ok = false, Error = "Выберите SM-server и введите ключ из 64 шестнадцатеричных символов." };
        try
        {
            var url = _remotes.UrlOf(tab) ?? throw new ArgumentException("Компьютер не найден.");
            var view = await Send(url, key, new(), ct);
            if (!view.Ok) return view;
            lock (_pairGate)
            {
                var pairs = LoadPairs(); pairs[tab] = new(Origin(url), WindowsSecret.Protect(key));
                Directory.CreateDirectory(Path.GetDirectoryName(_pairPath)!);
                File.WriteAllText(_pairPath + ".tmp", JsonSerializer.Serialize(pairs));
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(_pairPath + ".tmp", UnixFileMode.UserRead | UnixFileMode.UserWrite);
                File.Move(_pairPath + ".tmp", _pairPath, true);
            }
            return view;
        }
        catch (Exception ex) { return new TuningView { Ok = false, Error = ex.Message }; }
    }
    private async Task<TuningView> Send(string url, string key, TuningCommand command, CancellationToken ct)
    {
        string body = JsonSerializer.Serialize(command, TuningJson.Options);
        string time = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        string nonce = Guid.NewGuid().ToString("N");
        using var request = new HttpRequestMessage(HttpMethod.Post, Origin(url) + TuningSignature.Path);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add(TuningSignature.TimeHeader, time); request.Headers.Add(TuningSignature.NonceHeader, nonce);
        request.Headers.Add(TuningSignature.SignatureHeader, TuningSignature.Sign(key, "request", time, nonce, body));
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new InvalidOperationException("Ключ не подошёл или часы компьютеров расходятся больше чем на минуту.");
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed)
            throw new InvalidOperationException("Обновите SM-server до 1.2.0 и включите управление GPU на сервере.");
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > 256 * 1024) throw new InvalidOperationException("Слишком большой ответ сервера.");
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var limited = new MemoryStream(); var buffer = new byte[8192]; int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            if (limited.Length + read > 256 * 1024) throw new InvalidOperationException("Слишком большой ответ сервера.");
            limited.Write(buffer, 0, read);
        }
        var result = Encoding.UTF8.GetString(limited.ToArray());
        var signature = response.Headers.TryGetValues(TuningSignature.SignatureHeader, out var signatures) ? signatures.SingleOrDefault() : null;
        if (!TuningSignature.Matches(TuningSignature.Sign(key, "response", time, nonce, result), signature))
            throw new InvalidOperationException("Подпись ответа сервера не совпала. Данные не приняты.");
        return JsonSerializer.Deserialize<TuningView>(result, TuningJson.Options) ?? throw new InvalidOperationException("Пустой ответ сервера.");
    }
    public void Dispose() { _local.Dispose(); _http.Dispose(); }
}

internal static class WindowsSecret
{
    [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Size; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool CryptProtectData(ref Blob input, string description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true)] private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr pointer);
    private static byte[] Transform(byte[] bytes, bool protect)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Сопряжение GPU поддерживается в Windows.");
        var input = new Blob { Size = bytes.Length, Data = Marshal.AllocHGlobal(bytes.Length) };
        Blob output = default;
        try
        {
            Marshal.Copy(bytes, 0, input.Data, bytes.Length);
            bool ok = protect ? CryptProtectData(ref input, "SystemMonitor GPU control", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!ok) throw new CryptographicException(Marshal.GetLastWin32Error());
            var result = new byte[output.Size]; Marshal.Copy(output.Data, result, 0, result.Length); return result;
        }
        finally { Marshal.FreeHGlobal(input.Data); if (output.Data != IntPtr.Zero) LocalFree(output.Data); }
    }
    public static string Protect(string text) => OperatingSystem.IsWindows() ? Convert.ToBase64String(Transform(Encoding.UTF8.GetBytes(text), true)) : "unix:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
    public static string Unprotect(string text) => !OperatingSystem.IsWindows() && text.StartsWith("unix:") ? Encoding.UTF8.GetString(Convert.FromBase64String(text[5..])) : Encoding.UTF8.GetString(Transform(Convert.FromBase64String(text), false));
}
