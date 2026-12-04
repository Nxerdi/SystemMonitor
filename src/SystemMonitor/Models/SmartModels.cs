namespace SystemMonitor.Models;

/// Один ATA SMART-атрибут (12 байт в VendorSpecific-буфере драйвера).
public sealed class SmartAttribute
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// нормализованное текущее значение (обычно 1..253, больше — лучше)
    public int Value { get; set; }
    /// худшее нормализованное значение за время жизни диска
    public int Worst { get; set; }
    /// порог отказа производителя (null, если таблица порогов недоступна)
    public int? Threshold { get; set; }
    /// сырое значение (6 байт LE)
    public long Raw { get; set; }
    /// человекочитаемое сырое значение ("42 °C", "13 245 ч", ...)
    public string RawText { get; set; } = "";
    /// атрибут из «красного» списка (переназначенные/ожидающие/неисправимые сектора и т.п.)
    public bool Critical { get; set; }
    /// null — порога нет; иначе Value > Threshold
    public bool? Ok { get; set; }
}

/// Сенсор-заменитель SMART для NVMe/удалённых вкладок (то, что отдаёт LHM).
public sealed class SmartSensorValue
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public double? Value { get; set; }
    public string Unit { get; set; } = "";
}

public sealed class SmartReport
{
    public string DiskId { get; set; } = "";
    public string Model { get; set; } = "";
    public string Media { get; set; } = "";
    public string? Serial { get; set; }
    public int? DriveIndex { get; set; }
    /// "wmi-ata" — полная таблица атрибутов; "sensors" — только сенсоры; "none" — нет данных
    public string Source { get; set; } = "none";
    public bool FullSmartAvailable { get; set; }
    /// прогноз отказа от MSStorageDriver_FailurePredictStatus
    public bool? PredictFailure { get; set; }
    public double? Temperature { get; set; }
    public double? HealthPct { get; set; }
    public double? PowerOnHours { get; set; }
    public string? Note { get; set; }
    public long CollectedAt { get; set; }
    public List<SmartAttribute> Attributes { get; set; } = new();
    public List<SmartSensorValue> Sensors { get; set; } = new();
}
