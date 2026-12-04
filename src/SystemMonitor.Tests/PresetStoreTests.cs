using System.Text.Json.Nodes;
using SystemMonitor.Configuration;
using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

public sealed class PresetStoreTests : IDisposable
{
    private readonly string _cfgPath = Path.Combine(Path.GetTempPath(), $"sm-presets-{Guid.NewGuid():N}.json");
    private readonly AppConfig _cfg = new();
    private DateTimeOffset _now = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);
    private readonly PresetStore _store;

    public PresetStoreTests()
    {
        _store = new PresetStore(_cfg, new RuntimeInfo { ConfigPath = _cfgPath }, () => _now);
    }

    public void Dispose()
    {
        foreach (var f in new[] { _cfgPath, _cfgPath + ".bak", _cfgPath + ".tmp" })
            try { File.Delete(f); } catch { /* не важно */ }
    }

    private static JsonArray Layout(int count = 2, string type = "cpu.card")
    {
        var a = new JsonArray();
        for (var i = 0; i < count; i++)
            a.Add(new JsonObject { ["id"] = $"{type}#{i}", ["type"] = type, ["x"] = i * 3, ["y"] = 0, ["w"] = 3, ["h"] = 2 });
        return a;
    }

    [Fact]
    public void SavedPresetIsListedAndPersistedToConfigJson()
    {
        Assert.Null(_store.Save("  Игры  ", Layout()));

        var p = Assert.Single(_store.List());
        Assert.Equal("Игры", p.Name);                                      // пробелы по краям срезаны
        Assert.Equal(2, p.Widgets.Count);
        Assert.Equal(_now.ToUnixTimeSeconds(), p.SavedAt);

        var reloaded = Assert.Single(ConfigService.Load(_cfgPath).Presets);
        Assert.Equal("Игры", reloaded.Name);
        Assert.Equal(2, reloaded.Widgets.Count);
        Assert.Equal("cpu.card", (string?)reloaded.Widgets[0]!["type"]);
    }

    [Fact]
    public void SavingTheSameNameReplacesItCaseInsensitivelyAndKeepsTheOrder()
    {
        _store.Save("Работа", Layout(1));
        _store.Save("Игры", Layout(2));
        _now = _now.AddMinutes(5);

        Assert.Null(_store.Save("работа", Layout(4)));

        var list = _store.List();
        Assert.Equal(["работа", "Игры"], list.Select(p => p.Name));         // позиция прежняя, имя — как ввели в последний раз
        Assert.Equal(4, list[0].Widgets.Count);
        Assert.Equal(_now.ToUnixTimeSeconds(), list[0].SavedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ANameIsRequired(string? name)
    {
        Assert.NotNull(_store.Save(name, Layout()));
        Assert.Empty(_store.List());
    }

    [Fact]
    public void LongOrControlCharacterNamesAreRefused()
    {
        Assert.NotNull(_store.Save(new string('x', PresetStore.MaxNameLength + 1), Layout()));
        Assert.Null(_store.Save(new string('x', PresetStore.MaxNameLength), Layout()));
        Assert.NotNull(_store.Save("a\nb", Layout()));
        Assert.Single(_store.List());
    }

    [Fact]
    public void NumberOfPresetsIsCapped_ButReplacingStillWorks()
    {
        for (var i = 0; i < PresetStore.MaxPresets; i++) Assert.Null(_store.Save($"p{i}", Layout(1)));

        Assert.NotNull(_store.Save("лишний", Layout(1)));
        Assert.Null(_store.Save("P3", Layout(2)));                           // замена существующего не считается новым
        Assert.Equal(PresetStore.MaxPresets, _store.List().Count);
    }

    [Fact]
    public void BrokenLayoutsAreRefusedAndNothingIsSaved()
    {
        Assert.NotNull(_store.Save("a", null));
        Assert.NotNull(_store.Save("a", new JsonArray()));
        Assert.NotNull(_store.Save("a", new JsonArray(JsonValue.Create(5))));                                                    // не объект
        Assert.NotNull(_store.Save("a", new JsonArray(new JsonObject { ["type"] = "x", ["x"] = 0, ["y"] = 0, ["w"] = 1, ["h"] = 1 })));          // нет id
        Assert.NotNull(_store.Save("a", new JsonArray(new JsonObject { ["id"] = "i", ["type"] = "x", ["x"] = "0", ["y"] = 0, ["w"] = 1, ["h"] = 1 })));  // x строкой
        Assert.NotNull(_store.Save("a", new JsonArray(new JsonObject { ["id"] = "i", ["type"] = "x", ["x"] = 0, ["y"] = 0, ["w"] = 1 })));      // нет h
        Assert.NotNull(_store.Save("a", new JsonArray(new JsonObject { ["id"] = "i", ["type"] = "x", ["x"] = 0, ["y"] = 0, ["w"] = 1, ["h"] = 1, ["tab"] = 5 })));
        Assert.NotNull(_store.Save("a", new JsonArray(new JsonObject { ["id"] = new string('i', 500), ["type"] = "x", ["x"] = 0, ["y"] = 0, ["w"] = 1, ["h"] = 1 })));
        Assert.NotNull(_store.Save("a", Layout(PresetStore.MaxWidgets + 1)));
        Assert.Empty(_store.List());
        Assert.False(File.Exists(_cfgPath));                                  // ничего не записано на диск
    }

    [Fact]
    public void TheOptionalTabFieldIsAccepted() =>
        Assert.Null(_store.Save("a", new JsonArray(new JsonObject { ["id"] = "i", ["type"] = "gpu.card", ["x"] = 0, ["y"] = 0, ["w"] = 3, ["h"] = 2, ["tab"] = "remote-1" })));

    [Fact]
    public void ListReturnsCopiesSoCallersCannotChangeTheStoredPreset()
    {
        _store.Save("a", Layout(2));
        _store.List()[0].Widgets.Clear();
        Assert.Equal(2, _store.List()[0].Widgets.Count);
    }

    [Fact]
    public void DeleteRemovesByNameAndReportsUnknownNames()
    {
        _store.Save("Игры", Layout());
        Assert.False(_store.Delete("нет такого"));
        Assert.True(_store.Delete(" игры "));
        Assert.Empty(_store.List());
        Assert.Empty(ConfigService.Load(_cfgPath).Presets);
    }

    [Fact]
    public void RenameKeepsTheLayoutAndRefusesAForeignName()
    {
        _store.Save("Игры", Layout(3));
        _store.Save("Работа", Layout(1));

        Assert.Contains("уже есть", _store.Rename("Игры", "работа"));
        Assert.Equal("Пресет не найден.", _store.Rename("нет", "x"));
        Assert.NotNull(_store.Rename("Игры", "  "));

        Assert.Null(_store.Rename("Игры", "Стримы"));
        Assert.Null(_store.Rename("Стримы", "СТРИМЫ"));                       // смена регистра своего же имени допустима
        var p = _store.List().First();
        Assert.Equal("СТРИМЫ", p.Name);
        Assert.Equal(3, p.Widgets.Count);
        Assert.Equal("СТРИМЫ", ConfigService.Load(_cfgPath).Presets[0].Name);
    }

    [Fact]
    public void PresetsSurviveAConfigRoundTripWithOtherSettings()
    {
        _cfg.Dashboard.Title = "МОЙ";
        _store.Save("a", Layout());
        var loaded = ConfigService.Load(_cfgPath);
        Assert.Equal("МОЙ", loaded.Dashboard.Title);
        Assert.Single(loaded.Presets);
    }

    [Theory]
    [InlineData("manual", "manual")]
    [InlineData("NAME", "name")]
    [InlineData(" status ", "status")]
    [InlineData("address", "address")]
    [InlineData("", "manual")]
    [InlineData(null, "manual")]
    [InlineData("random", "manual")]
    public void TabSortModesNormalizeUnknownValuesToManual(string? input, string expected) =>
        Assert.Equal(expected, TabSortModes.Normalize(input));

    [Fact]
    public void TabSortDefaultsToManualAndIsStoredInTheConfig()
    {
        Assert.Equal("manual", new AppConfig().Dashboard.TabSort);
        _cfg.Dashboard.TabSort = "name";
        ConfigService.Save(_cfgPath, _cfg);
        Assert.Equal("name", ConfigService.Load(_cfgPath).Dashboard.TabSort);
    }
}
