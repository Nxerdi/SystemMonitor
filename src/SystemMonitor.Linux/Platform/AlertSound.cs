using System.Diagnostics;

namespace SystemMonitor.Services;

/// <summary>
/// Звук тревоги на Linux: внешний проигрыватель из того, что есть в системе (PulseAudio/PipeWire/ALSA/libcanberra).
/// Своя библиотека звука не нужна — тревога проигрывается отдельным короткоживущим процессом.
/// </summary>
public static class AlertSound
{
    private static int _playing;

    private static readonly string[] SoundFiles =
    {
        "/usr/share/sounds/freedesktop/stereo/alarm-clock-elapsed.oga",
        "/usr/share/sounds/freedesktop/stereo/dialog-warning.oga",
        "/usr/share/sounds/freedesktop/stereo/bell.oga",
    };

    public static bool Supported => OperatingSystem.IsLinux() && FindPlayer() != null;

    /// <summary>Проигрывает сигнал в фоне. Повторный вызов во время звучания игнорируется.</summary>
    public static void Play(string? file = null)
    {
        if (Interlocked.CompareExchange(ref _playing, 1, 0) != 0) return;
        _ = Task.Run(() =>
        {
            try { PlaySync(file); }
            catch (Exception ex) { AppLog.Warn($"alert sound failed: {ex.Message}"); }
            finally { Volatile.Write(ref _playing, 0); }
        });
    }

    internal static void PlaySync(string? file)
    {
        var player = FindPlayer();
        if (player == null) return;
        var target = !string.IsNullOrWhiteSpace(file) && File.Exists(file) ? file : SoundFiles.FirstOrDefault(File.Exists);
        if (!string.IsNullOrWhiteSpace(file) && target != file)
            AppLog.Warn($"alert sound file not found, using the system sound: {file}");

        var psi = new ProcessStartInfo(player) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in BuildArgs(player, target)) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        if (p != null && !p.WaitForExit(10_000))
        {
            try { p.Kill(); } catch { /* уже завершился */ }
        }
    }

    /// <summary>Аргументы проигрывателя; без файла — событие из звуковой темы (canberra) либо ничего.</summary>
    internal static string[] BuildArgs(string player, string? file)
    {
        var name = Path.GetFileName(player);
        if (name == "canberra-gtk-play") return file != null ? new[] { "-f", file } : new[] { "-i", "dialog-warning" };
        return file != null ? new[] { file } : Array.Empty<string>();
    }

    internal static string? FindPlayer() =>
        BrowserLauncher.FindInPath(new[] { "paplay", "pw-play", "canberra-gtk-play", "aplay" });
}
