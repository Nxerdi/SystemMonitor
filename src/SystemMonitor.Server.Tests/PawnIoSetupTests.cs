using System.Net;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace SystemMonitor.Server.Tests;

/// <summary>
/// Установка драйвера PawnIO без сети, реестра и прав администратора: всё, что трогает систему, подменяется
/// через <see cref="PawnIoSetup.Dependencies"/>. Настоящий хэш закреплённого файла проверяется только по виду.
/// </summary>
public class PawnIoSetupTests : IDisposable
{
    private static readonly byte[] GoodBytes = Encoding.ASCII.GetBytes("fake PawnIO_setup.exe payload");
    private static readonly string GoodHash = Convert.ToHexString(SHA256.HashData(GoodBytes)).ToLowerInvariant();

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "smsrv-pawnio-" + Guid.NewGuid().ToString("N"));
    private string WorkRoot => Path.Combine(_dir, "driver-setup");

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* не важно */ }
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = new();
        public Func<Uri, HttpResponseMessage> Respond { get; set; } = _ => Ok(GoodBytes);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(Respond(request.RequestUri!));
        }
    }

    /// Бесконечный несекаемый поток нулей: размер заранее неизвестен, значит, предел обязан сработать при чтении.
    private sealed class EndlessStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) { Array.Clear(buffer, offset, count); return count; }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    private static HttpResponseMessage Redirect(string to) =>
        new(HttpStatusCode.Found) { Headers = { Location = new Uri(to) } };

    private sealed class Rig
    {
        public readonly FakeHandler Http = new();
        public readonly StringWriter Output = new();
        public readonly List<string> Runs = new();
        public readonly List<string> Protected = new();
        /// Версия, которую «видит» реестр до установки (null — драйвера нет).
        public string? InstalledBefore;
        /// Версия после запуска установщика (null — установщик «отработал», а драйвера нет).
        public string? InstalledAfter = "2.2.0.0";
        public int InstallerExit;
        /// Что делает «установщик» с файлом, который ему дали (проверки пути и содержимого).
        public Func<string, Task>? OnRun;
        public Exception? RunnerThrows;
        public bool Ran;
        public readonly PawnIoSetup Setup;

        public Rig(string dir, string? expectedHash = null)
        {
            Setup = new PawnIoSetup(Output, new PawnIoSetup.Dependencies
            {
                InstalledVersion = () => Ran ? InstalledAfter : InstalledBefore,
                CreateHttpClient = () => new HttpClient(Http) { Timeout = Timeout.InfiniteTimeSpan },
                RunInstaller = async (path, _, _) =>
                {
                    Runs.Add(path);
                    if (OnRun != null) await OnRun(path);
                    if (RunnerThrows != null) throw RunnerThrows;
                    Ran = true;
                    return InstallerExit;
                },
                ExpectedSha256 = expectedHash ?? GoodHash,
                DataDirectory = dir,
                ProtectDirectory = d => { Directory.CreateDirectory(d); Protected.Add(d); }
            });
        }
    }

    private Rig NewRig(string? expectedHash = null) => new(_dir, expectedHash);

    // ---------- уже установлен ----------

    [Fact]
    public async Task AlreadyInstalled_NothingIsDownloadedOrRun()
    {
        var rig = NewRig();
        rig.InstalledBefore = "2.1.0.0";

        var code = await rig.Setup.RunAsync(null);

        Assert.Equal(PawnIoSetup.ExitOk, code);
        Assert.Empty(rig.Http.Requests);
        Assert.Empty(rig.Runs);
        Assert.Empty(rig.Protected);
        Assert.Contains("уже установлен", rig.Output.ToString());
        Assert.Contains("2.1.0.0", rig.Output.ToString());
    }

    // ---------- скачивание ----------

    [Fact]
    public async Task Download_InstallsTheVerifiedCopyFromTheProtectedFolder_AndCleansUp()
    {
        var rig = NewRig();
        rig.OnRun = path =>
        {
            // запускается копия в защищённом каталоге данных, а не файл из Temp, и это ровно проверенные байты
            Assert.StartsWith(WorkRoot + Path.DirectorySeparatorChar, path, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("PawnIO_setup.exe", Path.GetFileName(path));
            Assert.Equal(GoodBytes, File.ReadAllBytes(path));
            return Task.CompletedTask;
        };

        var code = await rig.Setup.RunAsync(null);

        Assert.Equal(PawnIoSetup.ExitOk, code);
        Assert.Single(rig.Runs);
        Assert.Equal(new Uri(PawnIoSetup.PinnedUrl), Assert.Single(rig.Http.Requests));
        Assert.Contains(_dir, rig.Protected);                       // каталог данных закрыт до создания рабочей папки
        Assert.False(Directory.Exists(WorkRoot));                    // рабочая папка удалена
        Assert.Contains("установлен", rig.Output.ToString());
    }

    [Fact]
    public async Task WrongHash_IsRejectedAndTheFileIsNeverExecuted()
    {
        var rig = NewRig(expectedHash: new string('a', 64));

        var code = await rig.Setup.RunAsync(null);

        Assert.Equal(PawnIoSetup.ExitFailed, code);
        Assert.Empty(rig.Runs);
        Assert.Contains("контрольная сумма", rig.Output.ToString());
        Assert.False(Directory.Exists(WorkRoot));
    }

    [Fact]
    public async Task TheDeclaredSizeAboveTheLimitIsRefusedBeforeReading()
    {
        var rig = NewRig();
        rig.Http.Respond = _ =>
        {
            var content = new ByteArrayContent(GoodBytes);
            content.Headers.ContentLength = PawnIoSetup.MaxInstallerBytes + 1;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        };

        Assert.Equal(PawnIoSetup.ExitFailed, await rig.Setup.RunAsync(null));
        Assert.Empty(rig.Runs);
        Assert.Contains("16 МБ", rig.Output.ToString());
    }

    [Fact]
    public async Task AStreamWithoutALengthIsCutAtTheLimit()
    {
        var rig = NewRig();
        rig.Http.Respond = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new EndlessStream()) };

        Assert.Equal(PawnIoSetup.ExitFailed, await rig.Setup.RunAsync(null));
        Assert.Empty(rig.Runs);
        Assert.False(Directory.Exists(WorkRoot));                    // недокачанный файл не остаётся на диске
    }

    [Fact]
    public async Task RedirectToAnAllowedCdnHost_IsFollowed()
    {
        var rig = NewRig();
        rig.Http.Respond = uri => uri.Host == "github.com"
            ? Redirect("https://release-assets.githubusercontent.com/github-production-release-asset/1/PawnIO_setup.exe?x=1")
            : Ok(GoodBytes);

        Assert.Equal(PawnIoSetup.ExitOk, await rig.Setup.RunAsync(null));
        Assert.Equal(2, rig.Http.Requests.Count);
        Assert.Equal("release-assets.githubusercontent.com", rig.Http.Requests[1].Host);
        Assert.Single(rig.Runs);
    }

    [Theory]
    [InlineData("https://evil.example.com/PawnIO_setup.exe")]            // чужой хост
    [InlineData("http://github.com/namazso/PawnIO.Setup/x.exe")]         // не https
    [InlineData("https://github.com.evil.example/x.exe")]                // похожий хост
    [InlineData("https://github.com:8443/x.exe")]                        // нестандартный порт
    public async Task RedirectToAnythingElse_IsRefusedWithoutAFollowUpRequest(string target)
    {
        var rig = NewRig();
        rig.Http.Respond = _ => Redirect(target);

        Assert.Equal(PawnIoSetup.ExitFailed, await rig.Setup.RunAsync(null));
        Assert.Single(rig.Http.Requests);                            // на чужой адрес запрос не ушёл
        Assert.Empty(rig.Runs);
    }

    [Fact]
    public async Task EndlessRedirectsStopAfterTheLimit()
    {
        var rig = NewRig();
        rig.Http.Respond = _ => Redirect(PawnIoSetup.PinnedUrl);

        Assert.Equal(PawnIoSetup.ExitFailed, await rig.Setup.RunAsync(null));
        Assert.Equal(PawnIoSetup.MaxRedirects + 1, rig.Http.Requests.Count);
        Assert.Contains("перенаправлений", rig.Output.ToString());
    }

    [Fact]
    public async Task HttpErrorIsReportedAsAFailure()
    {
        var rig = NewRig();
        rig.Http.Respond = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

        Assert.Equal(PawnIoSetup.ExitFailed, await rig.Setup.RunAsync(null));
        Assert.Contains("404", rig.Output.ToString());
        Assert.Empty(rig.Runs);
    }

    [Fact]
    public async Task NetworkExceptionIsReportedAsAFailureNotACrash()
    {
        var rig = NewRig();
        rig.Http.Respond = _ => throw new HttpRequestException("нет сети");

        Assert.Equal(PawnIoSetup.ExitFailed, await rig.Setup.RunAsync(null));
        Assert.Contains("нет сети", rig.Output.ToString());
    }

    // ---------- файл с диска (--driver-file) ----------

    [Fact]
    public async Task DriverFile_IsCopiedHashedAndTheCopyIsExecuted_WithoutTheNetwork()
    {
        var source = Path.Combine(Path.GetTempPath(), "smsrv-pawnio-src-" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllBytes(source, GoodBytes);
        try
        {
            var rig = NewRig();
            rig.OnRun = path =>
            {
                Assert.NotEqual(source, path);
                Assert.StartsWith(WorkRoot + Path.DirectorySeparatorChar, path, StringComparison.OrdinalIgnoreCase);
                return Task.CompletedTask;
            };

            Assert.Equal(PawnIoSetup.ExitOk, await rig.Setup.RunAsync(source));
            Assert.Empty(rig.Http.Requests);
            Assert.Single(rig.Runs);
            Assert.True(File.Exists(source));                        // чужой файл не удаляется
        }
        finally { File.Delete(source); }
    }

    [Fact]
    public async Task DriverFile_WithAWrongHash_IsNotExecuted()
    {
        var source = Path.Combine(Path.GetTempPath(), "smsrv-pawnio-src-" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllBytes(source, Encoding.ASCII.GetBytes("не тот файл"));
        try
        {
            var rig = NewRig();

            Assert.Equal(PawnIoSetup.ExitFailed, await rig.Setup.RunAsync(source));
            Assert.Empty(rig.Runs);
        }
        finally { File.Delete(source); }
    }

    [Fact]
    public async Task DriverFile_ThatDoesNotExistIsAnError_NotASilentDownload()
    {
        var rig = NewRig();

        Assert.Equal(PawnIoSetup.ExitFailed, await rig.Setup.RunAsync(Path.Combine(_dir, "нет-такого.exe")));
        Assert.Empty(rig.Http.Requests);
        Assert.Contains("не найден", rig.Output.ToString());
    }

    // ---------- коды выхода установщика ----------

    [Theory]
    [InlineData(0, PawnIoSetup.ExitOk)]
    [InlineData(PawnIoSetup.ExitRebootRequired, PawnIoSetup.ExitRebootRequired)]
    [InlineData(5, PawnIoSetup.ExitFailed)]                          // доступ запрещён
    [InlineData(1603, PawnIoSetup.ExitFailed)]
    [InlineData(PawnIoSetup.RunnerTimeout, PawnIoSetup.ExitFailed)]  // не уложился в срок
    public async Task InstallerExitCodesAreMapped(int installerExit, int expected)
    {
        var rig = NewRig();
        rig.InstallerExit = installerExit;

        Assert.Equal(expected, await rig.Setup.RunAsync(null));
        Assert.False(Directory.Exists(WorkRoot));                    // убрано при любом исходе
    }

    [Fact]
    public async Task SuccessCodeWithoutADriverInTheSystemIsStillAFailure()
    {
        var rig = NewRig();
        rig.InstalledAfter = null;                                   // установщик «отработал», в реестре ничего нет

        Assert.Equal(PawnIoSetup.ExitFailed, await rig.Setup.RunAsync(null));
        Assert.Contains("не появился", rig.Output.ToString());
    }

    [Fact]
    public async Task ARunnerThatThrowsDoesNotLeaveFilesBehind()
    {
        var rig = NewRig();
        rig.RunnerThrows = new InvalidOperationException("процесс не запустился");

        Assert.Equal(PawnIoSetup.ExitFailed, await rig.Setup.RunAsync(null));
        Assert.False(Directory.Exists(WorkRoot));
    }

    // ---------- чистые функции и константы ----------

    [Theory]
    [InlineData("https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe", true)]
    [InlineData("https://GitHub.com/x", true)]
    [InlineData("https://objects.githubusercontent.com/a", true)]
    [InlineData("https://release-assets.githubusercontent.com/a", true)]
    [InlineData("https://github-releases.githubusercontent.com/a", true)]
    [InlineData("http://github.com/x", false)]
    [InlineData("https://github.com.evil.example/x", false)]
    [InlineData("https://evilgithub.com/x", false)]
    [InlineData("https://api.github.com/x", false)]
    [InlineData("https://user:pass@github.com/x", false)]
    [InlineData("https://github.com:8443/x", false)]
    [InlineData("ftp://github.com/x", false)]
    public void OnlyHttpsOnTheGitHubAllowlistIsDownloadable(string url, bool expected) =>
        Assert.Equal(expected, PawnIoSetup.IsAllowedDownloadUri(new Uri(url)));

    [Fact]
    public void ARelativeOrMissingUriIsNotDownloadable()
    {
        Assert.False(PawnIoSetup.IsAllowedDownloadUri(null));
        Assert.False(PawnIoSetup.IsAllowedDownloadUri(new Uri("/x", UriKind.Relative)));
    }

    [Fact]
    public void HashComparisonIsCaseInsensitiveAndStrictAboutLength()
    {
        var hash = SHA256.HashData(GoodBytes);
        Assert.True(PawnIoSetup.HashMatches(hash, GoodHash));
        Assert.True(PawnIoSetup.HashMatches(hash, GoodHash.ToUpperInvariant()));
        Assert.False(PawnIoSetup.HashMatches(hash, new string('0', 64)));
        Assert.False(PawnIoSetup.HashMatches(hash, GoodHash[..62]));                 // обрезанный хэш не совпадает «по префиксу»
        Assert.False(PawnIoSetup.HashMatches(hash, new string('z', 64)));            // не шестнадцатеричная строка
        Assert.False(PawnIoSetup.HashMatches(hash[..16], GoodHash));
    }

    [Fact]
    public void PinnedConstantsAreConsistent()
    {
        Assert.Matches("^[0-9a-f]{64}$", PawnIoSetup.PinnedSha256);
        var url = new Uri(PawnIoSetup.PinnedUrl);
        Assert.True(PawnIoSetup.IsAllowedDownloadUri(url));
        Assert.Equal("github.com", url.Host);
        Assert.Contains("/" + PawnIoSetup.PinnedVersion + "/", url.AbsolutePath);    // версия в адресе совпадает с закреплённой
        Assert.EndsWith("PawnIO_setup.exe", url.AbsolutePath);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(3010, true)]
    [InlineData(1, false)]
    [InlineData(-1, false)]
    [InlineData(1641, false)]            // «перезагрузка уже начата» от MSI — для PawnIO_setup.exe не ожидаемый код
    public void OnlyZeroAndRebootRequiredAreSuccess(int code, bool expected) =>
        Assert.Equal(expected, PawnIoSetup.IsSuccessCode(code));
}
