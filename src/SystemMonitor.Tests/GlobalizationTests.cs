using System.Globalization;
using System.Xml.Linq;
using Xunit;

namespace SystemMonitor.Tests;

/// <summary>
/// Смена раскладки клавиатуры роняла приложение: WinForms создаёт CultureInfo по LCID раскладки, а в invariant-сборке это исключение.
/// Глобализация у Windows-приложения теперь включена, а форматирование остаётся инвариантным.
/// </summary>
public class GlobalizationTests
{
    private static string CsprojPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "SystemMonitor.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "SystemMonitor", "SystemMonitor.csproj");
    }

    [Fact]
    public void TheWinFormsAppIsNotBuiltInGlobalizationInvariantMode()
    {
        var value = XDocument.Load(CsprojPath()).Descendants("InvariantGlobalization").Select(e => e.Value.Trim()).SingleOrDefault();
        Assert.NotEqual("true", value?.ToLowerInvariant());
    }

    [Theory]
    [InlineData(0x0409)]   // en-US
    [InlineData(0x0419)]   // ru-RU
    public void KeyboardLayoutCulturesCanBeCreated(int lcid) =>
        Assert.Equal(lcid, new CultureInfo(lcid).LCID);

    [Fact]
    public void FormattingStaysInvariantWhateverTheWindowsLocale()
    {
        var culture = CultureInfo.CurrentCulture;
        var ui = CultureInfo.CurrentUICulture;
        var defCulture = CultureInfo.DefaultThreadCurrentCulture;
        var defUi = CultureInfo.DefaultThreadCurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");   // как у пользователя: запятая в дробях
            Program.UseInvariantFormatting();

            Assert.Equal("1.5", 1.5.ToString());
            Assert.Same(CultureInfo.InvariantCulture, CultureInfo.DefaultThreadCurrentCulture);
            var onPool = Task.Run(() => 2.25.ToString()).Result;
            Assert.Equal("2.25", onPool);                               // потоки пула тоже инвариантны
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = ui;
            CultureInfo.DefaultThreadCurrentCulture = defCulture;
            CultureInfo.DefaultThreadCurrentUICulture = defUi;
        }
    }
}
