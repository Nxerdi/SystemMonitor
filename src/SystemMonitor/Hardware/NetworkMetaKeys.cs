namespace SystemMonitor.Hardware;

/// <summary>
/// Ключи <see cref="HardwareDto.Meta"/> сетевого узла: свойства интерфейса, которые не выражаются сенсорами.
/// Общие для всех источников (Windows-нативный, Linux), поэтому лежат отдельно от платформенного кода;
/// <c>SnapshotBuilder</c> читает их, не зная, откуда пришло дерево.
/// </summary>
public static class NetworkMetaKeys
{
    /// Тип интерфейса: "Ethernet", "Wi-Fi", "WWAN"…
    public const string Kind = "nic_kind";
    /// Состояние линка: "up" | "down".
    public const string Status = "nic_status";
    /// Скорость линка в битах в секунду (число строкой).
    public const string SpeedBps = "nic_speed_bps";
}
