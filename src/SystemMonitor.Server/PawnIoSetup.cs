using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using Microsoft.Win32;
using SystemMonitor.Services;

namespace SystemMonitor.Server;

/// <summary>
/// Скачивает и ставит драйвер PawnIO (pawnio.eu), который нужен серверу для температур, мощности процессора и датчиков платы.
/// Вызывается установщиком (<c>SystemMonitor.Server.exe --install-driver</c>) и вручную: сервер сам умеет всё, что нужно,
/// а установщик Inno Setup только запускает его и читает код возврата.
///
/// Безопасность: драйвер работает в ядре, поэтому берётся только закреплённая версия с проверкой SHA-256 всего файла
/// (подпись namazso.eu проверена при закреплении), качается только по https с белого списка хостов, а проверяется и запускается
/// копия в каталоге данных сервера (там права только у SYSTEM и администраторов): пользовательский Temp повышенному процессу
/// не годится — файл успели бы подменить между проверкой и запуском.
/// </summary>
public sealed class PawnIoSetup
{
    // Чтобы обновить версию: взять релиз namazso/PawnIO.Setup, скачать PawnIO_setup.exe, проверить подпись
    // (Get-AuthenticodeSignature) и посчитать SHA-256, затем поменять три константы.
    internal const string PinnedVersion = "2.2.0";
    internal const string PinnedSha256 = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032";
    internal const string PinnedUrl = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe";

    internal const long MaxInstallerBytes = 16 * 1024 * 1024;
    internal const int MaxRedirects = 5;
    internal static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(120);
    internal static readonly TimeSpan InstallTimeout = TimeSpan.FromMinutes(5);

    // Коды выхода --install-driver; 3010 — стандартный ERROR_SUCCESS_REBOOT_REQUIRED, его же возвращает и сам PawnIO_setup.exe
    public const int ExitOk = 0;
    public const int ExitFailed = 1;
    public const int ExitBadArguments = 2;
    public const int ExitRebootRequired = 3010;
    /// Код, которым <see cref="Dependencies.RunInstaller"/> сообщает, что установщик не уложился в срок и был остановлен.
    internal const int RunnerTimeout = -2;

    /// Хосты, на которые GitHub перенаправляет загрузку релизов; остальные хосты (и любая схема, кроме https) отклоняются.
    private static readonly string[] AllowedHosts =
    [
        "github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com", "github-releases.githubusercontent.com"
    ];

    /// <summary>Всё, что трогает систему, вынесено сюда, чтобы логику можно было проверить без сети, реестра и прав администратора.</summary>
    public sealed class Dependencies
    {
        /// Версия установленного PawnIO (DisplayVersion) или null, если драйвера нет.
        public Func<string?> InstalledVersion { get; init; } = ReadInstalledVersion;
        public Func<HttpClient> CreateHttpClient { get; init; } = CreateDefaultClient;
        /// Запускает установщик (путь, срок, отмена) и возвращает его код выхода или <see cref="RunnerTimeout"/>.
        public Func<string, TimeSpan, CancellationToken, Task<int>> RunInstaller { get; init; } = RunInstallerProcess;
        /// Ожидаемый SHA-256 установщика; в тестах подменяется хэшем тестового файла, в работе всегда <see cref="PinnedSha256"/>.
        public string ExpectedSha256 { get; init; } = PinnedSha256;
        /// Каталог данных сервера, в котором создаётся рабочая папка.
        public string DataDirectory { get; init; } = ServerConfigStore.DefaultDirectory;
        /// Закрывает каталог данных от обычных пользователей (создаётся, если его нет).
        public Action<string> ProtectDirectory { get; init; } = dir =>
        {
            Directory.CreateDirectory(dir);
            ServerConfigStore.ProtectDirectory(dir);
        };
    }

    private readonly Dependencies _deps;
    private readonly TextWriter _out;

    public PawnIoSetup(TextWriter output, Dependencies? deps = null)
    {
        _out = output;
        _deps = deps ?? new Dependencies();
    }

    /// <summary>Точка входа для <c>--install-driver</c>: код выхода см. <see cref="ExitOk"/> и соседние.</summary>
    public static Task<int> RunAsync(string? driverFile, TextWriter output, CancellationToken ct = default) =>
        new PawnIoSetup(output).RunAsync(driverFile, ct);

    public async Task<int> RunAsync(string? driverFile, CancellationToken ct = default)
    {
        var installed = _deps.InstalledVersion();
        if (installed != null)
        {
            _out.WriteLine($"PawnIO уже установлен (версия {installed}), загрузка не нужна.");
            return ExitOk;
        }

        string? workDir = null;
        try
        {
            _deps.ProtectDirectory(_deps.DataDirectory);
            workDir = Path.Combine(_deps.DataDirectory, "driver-setup", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workDir);
            var setupPath = Path.Combine(workDir, "PawnIO_setup.exe");

            if (!string.IsNullOrWhiteSpace(driverFile))
            {
                _out.WriteLine($"Беру установщик PawnIO из файла: {driverFile}");
                CopyLocal(driverFile, setupPath);
            }
            else
            {
                _out.WriteLine($"Скачиваю PawnIO {PinnedVersion} (github.com/namazso/PawnIO.Setup)…");
                await DownloadAsync(setupPath, ct);
            }

            if (!HashMatches(setupPath))
            {
                _out.WriteLine("Ошибка: контрольная сумма PawnIO_setup.exe не совпала с ожидаемой для версии " +
                               $"{PinnedVersion}. Файл отклонён и не запускался.");
                return ExitFailed;
            }

            _out.WriteLine("Контрольная сумма верна, устанавливаю драйвер (до 5 минут)…");
            var code = await _deps.RunInstaller(setupPath, InstallTimeout, ct);
            if (code == RunnerTimeout)
            {
                _out.WriteLine("Ошибка: установщик PawnIO не завершился за 5 минут и был остановлен.");
                return ExitFailed;
            }
            if (!IsSuccessCode(code))
            {
                _out.WriteLine($"Ошибка: установщик PawnIO вернул код {code}.");
                return ExitFailed;
            }

            var after = _deps.InstalledVersion();
            if (after == null)
            {
                _out.WriteLine("Ошибка: установщик PawnIO завершился, но драйвер в системе не появился.");
                return ExitFailed;
            }
            if (code == ExitRebootRequired)
            {
                _out.WriteLine($"PawnIO {after} установлен. Нужна перезагрузка, чтобы драйвер заработал.");
                return ExitRebootRequired;
            }
            _out.WriteLine($"PawnIO {after} установлен.");
            return ExitOk;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _out.WriteLine("Ошибка: загрузка PawnIO не уложилась в 2 минуты.");
            return ExitFailed;
        }
        catch (PawnIoSetupException ex)
        {
            _out.WriteLine("Ошибка: " + ex.Message);
            return ExitFailed;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or InvalidOperationException
                                       or System.ComponentModel.Win32Exception)
        {
            _out.WriteLine($"Ошибка: {ex.GetType().Name}: {ex.Message}");
            return ExitFailed;
        }
        finally
        {
            if (workDir != null) TryDeleteWorkDir(workDir);
        }
    }

    // ---------- проверки (чистые функции) ----------

    /// <summary>Можно ли идти по этому адресу при загрузке: только https, порт по умолчанию, без логина, хост из белого списка.</summary>
    internal static bool IsAllowedDownloadUri(Uri? uri) =>
        uri is { IsAbsoluteUri: true } &&
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo) &&
        AllowedHosts.Contains(uri.IdnHost, StringComparer.OrdinalIgnoreCase);

    /// <summary>Совпадает ли SHA-256 с ожидаемым (без учёта регистра, сравнение за постоянное время).</summary>
    internal static bool HashMatches(ReadOnlySpan<byte> sha256, string expectedHex = PinnedSha256)
    {
        if (sha256.Length != 32 || expectedHex.Length != 64) return false;
        byte[] expected;
        try { expected = Convert.FromHexString(expectedHex); }
        catch (FormatException) { return false; }
        return CryptographicOperations.FixedTimeEquals(sha256, expected);
    }

    internal static bool IsSuccessCode(int code) => code is 0 or ExitRebootRequired;

    private bool HashMatches(string path)
    {
        using var stream = File.OpenRead(path);
        return HashMatches(SHA256.HashData(stream), _deps.ExpectedSha256);
    }

    // ---------- получение файла ----------

    private static void CopyLocal(string source, string destination)
    {
        var info = new FileInfo(source);
        if (!info.Exists) throw new PawnIoSetupException($"файл не найден: {source}");
        if (info.Length > MaxInstallerBytes) throw new PawnIoSetupException($"файл слишком большой ({info.Length / 1024} КБ): это не PawnIO_setup.exe");
        // копия в защищённом каталоге: проверяется и запускается именно она, а не исходный файл
        File.Copy(source, destination, overwrite: false);
    }

    private async Task DownloadAsync(string destination, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(DownloadTimeout);
        using var http = _deps.CreateHttpClient();

        var uri = new Uri(PinnedUrl);
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!IsAllowedDownloadUri(uri)) throw new PawnIoSetupException($"адрес загрузки не разрешён: {uri.Host}");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token);

            if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                var location = response.Headers.Location;
                if (location == null) throw new PawnIoSetupException("сервер перенаправил запрос без адреса");
                uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
                continue;
            }
            if (!response.IsSuccessStatusCode) throw new PawnIoSetupException($"сервер ответил HTTP {(int)response.StatusCode}");
            if (response.Content.Headers.ContentLength > MaxInstallerBytes)
                throw new PawnIoSetupException("файл больше допустимых 16 МБ");

            await using var source = await response.Content.ReadAsStreamAsync(cts.Token);
            await using var target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            var buffer = new byte[64 * 1024];
            long total = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cts.Token)) > 0)
            {
                total += read;
                if (total > MaxInstallerBytes) throw new PawnIoSetupException("файл больше допустимых 16 МБ");
                await target.WriteAsync(buffer.AsMemory(0, read), cts.Token);
            }
            return;
        }
        throw new PawnIoSetupException($"слишком много перенаправлений (больше {MaxRedirects})");
    }

    private static void TryDeleteWorkDir(string workDir)
    {
        try
        {
            Directory.Delete(workDir, recursive: true);
            var parent = Path.GetDirectoryName(workDir);
            if (parent != null && Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any()) Directory.Delete(parent);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"не удалось удалить {workDir}: {ex.Message}");
        }
    }

    // ---------- настоящая среда ----------

    private static HttpClient CreateDefaultClient()
    {
        // перенаправления выполняем сами: каждый переход проверяется по белому списку
        var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = true }) { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SystemMonitor.Server");
        return http;
    }

    /// <summary>Версия PawnIO из списка установленных программ (64- и 32-разрядное представление реестра) или null.</summary>
    internal static string? ReadInstalledVersion()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var key = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
            if (key == null) continue;
            var version = (key.GetValue("DisplayVersion") as string)?.Trim();
            return string.IsNullOrEmpty(version) ? "неизвестная" : version;
        }
        return null;
    }

    private static async Task<int> RunInstallerProcess(string path, TimeSpan timeout, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(path)!
        };
        psi.ArgumentList.Add("-install");
        psi.ArgumentList.Add("-silent");
        using var process = Process.Start(psi) ?? throw new PawnIoSetupException("не удалось запустить установщик PawnIO");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(cts.Token);
            return process.ExitCode;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            try { process.Kill(entireProcessTree: true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { /* уже завершился */ }
            return RunnerTimeout;
        }
    }

    /// <summary>Понятная причина отказа, которую можно показать пользователю как есть.</summary>
    internal sealed class PawnIoSetupException(string message) : Exception(message);
}
