namespace SystemMonitor.Monitoring;

public static class Units
{
    public static string ForSensorType(string sensorType) => sensorType switch
    {
        "Temperature" => "°C",
        "Load" or "Level" or "Factor" => "%",
        "Voltage" => "V",
        "Clock" => "MHz",
        "Frequency" => "Hz",
        "Power" => "W",
        "Current" => "A",
        "Energy" => "mWh",
        "Fan" => "RPM",
        "Flow" => "L/h",
        "Data" => "GB",
        "SmallData" => "MB",
        "Throughput" => "B/s",
        "Noise" => "dBA",
        "Humidity" => "%",
        _ => ""
    };

    public static string ForMetricKey(string key) => key switch
    {
        _ when key.EndsWith(".temperature") || key.EndsWith(".hotspot") => "°C",
        _ when key.EndsWith(".load") || key.EndsWith("_load") || key.EndsWith(".activity") || key.EndsWith(".health") => "%",
        _ when key.EndsWith(".power") => "W",
        _ when key.EndsWith(".clock") || key.EndsWith("core_clock") || key.EndsWith("memory_clock") => "MHz",
        _ when key.EndsWith(".rate") || key.Contains("read_rate") || key.Contains("write_rate") => "B/s",
        _ when key.EndsWith(".upload") || key.EndsWith(".download") => "B/s",
        _ => ""
    };
}
