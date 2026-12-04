namespace SystemMonitor.Services;

public sealed class RuntimeInfo
{
    public bool Elevated { get; init; }
    public string ConfigPath { get; init; } = "";
}
