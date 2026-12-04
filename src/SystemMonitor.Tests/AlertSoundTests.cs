using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

/// Путь к звуку тревоги приходит из HTTP API и config.json: UNC и не-.wav должны отсекаться до File.Exists.
public class AlertSoundTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(@"\\evil\share\a.wav", false)]
    [InlineData(@"\\?\UNC\evil\share\a.wav", false)]
    [InlineData(@"\\.\pipe\x", false)]
    [InlineData(@"//evil/share/a.wav", false)]
    [InlineData(@"\/evil/share/a.wav", false)]      // смешанные разделители: тоже UNC
    [InlineData(@"/\evil\share\a.wav", false)]
    [InlineData(@"//?/UNC/evil/share/a.wav", false)]
    [InlineData(@"C:\sounds\a.wav:stream", false)]  // альтернативный поток
    [InlineData(@"C:\sounds\a.wav.", false)]        // хвостовая точка
    [InlineData(@"1:\sounds\a.wav", false)]         // «диск» не из букв
    [InlineData(@"C:a.wav", false)]                 // относительно текущего каталога диска
    [InlineData(@"relative.wav", false)]
    [InlineData(@"C:\Windows\Media\notify.mp3", false)]
    [InlineData(@"C:\sounds\noext", false)]
    [InlineData(@"C:\Windows\Media\Alarm01.wav", true)]
    [InlineData(@"D:\sounds\a.WAV", true)]
    [InlineData(@"C:/Windows/Media/Alarm01.wav", true)]  // прямые слэши после буквы диска допустимы
    public void IsSafeSoundPath(string? file, bool expected)
    {
        Assert.Equal(expected, AlertSound.IsSafeSoundPath(file));
    }
}
