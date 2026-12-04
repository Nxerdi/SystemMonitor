using System.Text.RegularExpressions;

namespace SystemMonitor.Monitoring;

/// Разбор идентификаторов накопителей. Источники дают разные схемы
/// (`/hdd/0`, `/nvme/1`, `/native/pd/1`), но число в конце — это номер
/// физического диска Windows (PhysicalDriveN), общий якорь для всех слоёв.
public static partial class StorageIds
{
    public static string Key(string identifier) => string.Concat(identifier.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-'));
    [GeneratedRegex(@"(?:hdd|nvme|pd)[-/](\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex RxDriveIndex();

    /// <summary>Номер физического диска из идентификатора или из sanitized-id ("-native-pd-1" → 1).</summary>
    public static int? DriveIndexOf(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        var matches = RxDriveIndex().Matches(id);
        if (matches.Count == 0) return null;
        return int.TryParse(matches[^1].Groups[1].Value, out var i) ? i : null;
    }
}
