using System.Reflection;

namespace SystemMonitor.Hardware.Native.Pawn;

/// <summary>
/// Скомпилированные модули PawnIO (Hardware/Native/Pawn/Blobs/*.bin), вшитые в exe
/// как ресурсы "Pawn.&lt;Имя&gt;.bin". Исходники модулей — https://github.com/namazso/PawnIO.Modules
/// (LGPL-2.1-or-later, см. Blobs/NOTICE.md); бинарники взяты из LibreHardwareMonitorLib 0.9.6.
/// </summary>
public static class PawnBlobs
{
    public static byte[] Get(string name)
    {
        using var stream = typeof(PawnBlobs).Assembly.GetManifestResourceStream($"Pawn.{name}.bin")
            ?? throw new FileNotFoundException($"PawnIO-блоб {name} не вшит в сборку");
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return data;
    }

    public static IReadOnlyList<string> Available() =>
        typeof(PawnBlobs).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("Pawn.", StringComparison.Ordinal) && n.EndsWith(".bin", StringComparison.Ordinal))
            .Select(n => n[5..^4])
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
}
