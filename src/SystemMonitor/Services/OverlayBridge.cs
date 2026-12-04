namespace SystemMonitor.Services;

/// <summary>
/// Мост между ASP.NET API (/api/overlay, свой поток) и нативным окном оверлея
/// (свой STA UI-поток, см. Program.RunTrayUi): конфиг меняется через HTTP, а
/// применить новый hotkey/видимость должен сам OverlayWindow на своём потоке.
/// Событие вместо прямой ссылки — чтобы не тащить WinForms-типы в API-слой.
/// </summary>
public sealed class OverlayBridge
{
    private readonly object _gate = new();
    private bool? _hotkeyRegistered;
    private int _hotkeyError;
    private long _requestedVersion;
    private long _appliedVersion;

    public bool? HotkeyRegistered { get { lock (_gate) return _hotkeyRegistered; } }
    public int HotkeyError { get { lock (_gate) return _hotkeyError; } }
    public long RequestedVersion { get { lock (_gate) return _requestedVersion; } }
    public long AppliedVersion { get { lock (_gate) return _appliedVersion; } }

    public void SetHotkeyStatus(bool? registered, int error = 0)
    {
        lock (_gate)
        {
            _hotkeyRegistered = registered;
            _hotkeyError = registered == false ? error : 0;
        }
    }

    public event Action? ConfigChanged;

    public void NotifyConfigChanged()
    {
        long version;
        lock (_gate) version = ++_requestedVersion;
        var handler = ConfigChanged;
        if (handler == null) MarkApplied(version);
        else handler();
    }

    public void MarkApplied(long version)
    {
        lock (_gate) _appliedVersion = Math.Max(_appliedVersion, Math.Min(version, _requestedVersion));
    }

    public async Task WaitAppliedAsync(TimeSpan timeout)
    {
        // Ждём снимок версии: более поздние запросы не продлевают ожидание.
        var version = RequestedVersion;
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (AppliedVersion < version)
        {
            var remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero) return;
            await Task.Delay(remaining < TimeSpan.FromMilliseconds(25)
                ? remaining : TimeSpan.FromMilliseconds(25)).ConfigureAwait(false);
        }
    }
}
