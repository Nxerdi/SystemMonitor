using System.Globalization;
using System.Text.RegularExpressions;

namespace SystemMonitor.Hardware.Linux;

public interface ILinuxGpuProvider
{
    string Id { get; }
    IReadOnlyList<HardwareDto> Read(DateTimeOffset now);
}

public sealed record LinuxModuleStatus(string Id, string Status, string Detail, int Sensors);

// Все обращения к procfs/sysfs проходят через корень, переданный источнику.
internal sealed class LinuxFs(string root)
{
    private readonly string _root = Path.GetFullPath(root);

    public string PathOf(string path) => Path.Combine(_root, (OperatingSystem.IsWindows() ? path.Replace(":", "__colon__", StringComparison.Ordinal) : path).TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

    public string? Read(string path)
    {
        try { return File.ReadAllText(PathOf(path)).Trim(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public string[] Entries(string path)
    {
        try { return Directory.GetFileSystemEntries(PathOf(path)).Select(Path.GetFileName).Where(x => x != null).Cast<string>().Select(x => OperatingSystem.IsWindows() ? x.Replace("__colon__", ":", StringComparison.Ordinal) : x).OrderBy(x => x, StringComparer.Ordinal).ToArray(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    public bool Exists(string path) => File.Exists(PathOf(path)) || Directory.Exists(PathOf(path));
    public double? Number(string path) => double.TryParse(Read(path), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : null;
    public long? Integer(string path) => long.TryParse(Read(path), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;
    public ulong? Unsigned(string path) => ulong.TryParse(Read(path), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;
}

internal static class LinuxDto
{
    public static HardwareDto Node(string id, string name, string type) => new() { Identifier = id, Name = name, Type = type };

    public static void Add(HardwareDto node, string type, int index, string name, double? value)
    {
        if (value is not { } n || !double.IsFinite(n)) return;
        node.Sensors.Add(new SensorDto { Identifier = $"{node.Identifier}/{type.ToLowerInvariant()}/{index}", Parent = node.Identifier, Name = name, Type = type, Value = n });
    }

    /// <summary>У ядра нет красивого названия карты (оно в базе pci.ids), поэтому подписываем семейство и PCI-идентификатор устройства.</summary>
    public static string PciName(string family, string? deviceId) =>
        string.IsNullOrWhiteSpace(deviceId) ? family : $"{family} [{deviceId.Trim().Replace("0x", "", StringComparison.OrdinalIgnoreCase)}]";

    public static string Label(LinuxFs fs, string dir, string file) => fs.Read($"{dir}/{file.Replace("_input", "_label", StringComparison.Ordinal)}") ?? file.Replace("_input", "", StringComparison.Ordinal);
    public static int Channel(string file, string prefix) => int.TryParse(Regex.Match(file, $"^{prefix}(\\d+)_input$").Groups[1].Value, out var n) ? n - 1 : 0;
}
