using System.Media;
using System.Runtime.Versioning;

namespace SystemMonitor.Services;

/// <summary>
/// Звук тревоги. Своим файлом (.wav) или встроенным сигналом.
/// Встроенный — Console.Beep, а не SystemSounds: системная схема звуков может быть
/// выключена («Без звука»), и тогда SystemSounds молчит — для сигнализации это не годится.
/// </summary>
public static class AlertSound
{
    private static int _playing;

    /// true — на этой ОС есть звуковое оповещение (Windows: SoundPlayer/Beep; Linux-сборка подменяет класс своим).
    public static bool Supported => OperatingSystem.IsWindows();

    /// Двухтональный сигнал: короткий-высокий, чтобы отличался от системных уведомлений.
    private static readonly (int Freq, int Ms)[] Pattern = { (988, 180), (1319, 320) };

    /// <summary>Проигрывает сигнал в фоне. Повторный вызов во время звучания игнорируется.</summary>
    [SupportedOSPlatform("windows")]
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

    [SupportedOSPlatform("windows")]
    internal static void PlaySync(string? file)
    {
        if (!string.IsNullOrWhiteSpace(file))
        {
            // File.Exists по UNC-пути уже открывает SMB-сессию к чужому хосту (утечка NTLM-хэша) — проверяем путь до обращения к файлу
            if (!IsSafeSoundPath(file))
            {
                AppLog.Warn($"alert sound path rejected (need an absolute local .wav): {file}");
            }
            else if (File.Exists(file))
            {
                using var player = new SoundPlayer(file);
                player.PlaySync();
                return;
            }
            else
            {
                AppLog.Warn($"alert sound file not found, using built-in beep: {file}");
            }
        }

        foreach (var (freq, ms) in Pattern)
            Console.Beep(freq, ms);
    }

    /// Звук можно взять только из абсолютного локального .wav с явной буквой диска: без UNC (\\host\share), \\?\ и \\.\,
    /// без смешанных разделителей вроде \/host/share (Windows считает оба символа разделителями и открывает SMB-сессию),
    /// без относительных путей и без «:» дальше буквы диска (альтернативные потоки).
    internal static bool IsSafeSoundPath(string? file)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(file)) return false;
            if (!Path.IsPathFullyQualified(file)) return false;
            if (file.Length < 4 || !char.IsAsciiLetter(file[0]) || file[1] != ':' || file[2] is not ('\\' or '/')) return false;
            if (file.IndexOf(':', 2) >= 0) return false;
            return file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
