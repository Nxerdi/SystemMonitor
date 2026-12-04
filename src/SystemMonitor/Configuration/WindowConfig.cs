namespace SystemMonitor.Configuration;

/// <summary>
/// Окно приложения (WebView2). Тот же подход, что у Discord: дашборд открывается
/// в собственном окне Chromium, а не во вкладке браузера. Геометрия запоминается.
/// </summary>
public sealed class WindowConfig
{
    /// false — работаем как раньше, только трей + браузер.
    public bool Enabled { get; set; } = true;

    /// Открывать окно сразу при запуске; false — только по клику в трее.
    public bool ShowOnStart { get; set; } = true;

    /// Крестик прячет окно в трей (как в Discord), а не закрывает программу.
    public bool CloseToTray { get; set; } = true;

    public int Width { get; set; } = 1440;
    public int Height { get; set; } = 900;
    /// null — центрировать по экрану.
    public int? X { get; set; }
    public int? Y { get; set; }
    public bool Maximized { get; set; }
    /// Масштаб содержимого, 1.0 = 100%.
    public double Zoom { get; set; } = 1.0;
}
