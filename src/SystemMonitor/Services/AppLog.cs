namespace SystemMonitor.Services;

public static class AppLog
{
    private static readonly object Gate = new();
    private static string _logDir = "";
    private const long MaxFileBytes = 4 * 1024 * 1024;

    public static bool DebugEnabled { get; private set; }

    /// <param name="tempFallback">true (приложение) — при недоступном каталоге писать в общий Temp; служба с правами SYSTEM
    /// этого не делает: каталог в Temp мог бы подготовить кто угодно.</param>
    public static void Init(string logDir, bool debug, bool tempFallback = true)
    {
        DebugEnabled = debug;
        try
        {
            Directory.CreateDirectory(logDir);
            _logDir = logDir;
        }
        catch
        {
            if (!tempFallback) { _logDir = ""; return; }
            try { Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "system-monitor-logs")); _logDir = Path.Combine(Path.GetTempPath(), "system-monitor-logs"); }
            catch { _logDir = ""; }
        }
    }

    public static void Debug(string msg) { if (DebugEnabled) Write("DBG", ConsoleColor.DarkGray, msg, null); }
    public static void Info(string msg) => Write("INF", ConsoleColor.Gray, msg, null);
    public static void Warn(string msg) => Write("WRN", ConsoleColor.Yellow, msg, null);
    public static void Error(string msg, Exception? ex = null) => Write("ERR", ConsoleColor.Red, msg, ex);

    private static void Write(string lvl, ConsoleColor color, string msg, Exception? ex)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{lvl}] {msg}";
        if (ex != null) line += Environment.NewLine + ex.ToString();
        lock (Gate)
        {
            try
            {
                var prev = Console.ForegroundColor;
                Console.ForegroundColor = color;
                Console.WriteLine(line);
                Console.ForegroundColor = prev;
            }
            catch { }
            if (_logDir.Length > 0)
            {
                try
                {
                    var file = Path.Combine(_logDir, "app.log");
                    if (File.Exists(file))
                    {
                        var fi = new FileInfo(file);
                        if (fi.Length > MaxFileBytes)
                        {
                            var old = Path.Combine(_logDir, "app.old.log");
                            if (File.Exists(old)) File.Delete(old);
                            File.Move(file, old);
                        }
                    }
                    File.AppendAllText(file, line + Environment.NewLine);
                }
                catch { }
            }
        }
    }
}
