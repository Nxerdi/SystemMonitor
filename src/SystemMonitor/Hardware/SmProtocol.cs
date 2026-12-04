using System.Text.Json;
using System.Text.Json.Serialization;

namespace SystemMonitor.Hardware;

/// <summary>
/// Протокол SM v1: как SM-server (лёгкий сервер без интерфейса на мониторимой машине) отдаёт датчики,
/// а sm-client (основное приложение) их забирает. Файл общий: подключён и в SystemMonitor, и в
/// SystemMonitor.Server, чтобы формат описывался в одном месте.
///
/// Все запросы — GET, ничего не меняют на сервере. Ключ (токен) НЕ обязателен: по умолчанию сервер отдаёт данные любому
/// адресу из allowedNetworks. Если администратор включил <c>requireToken</c>, /api/v1/info и /api/v1/tree требуют заголовок
/// <c>Authorization: Bearer &lt;токен&gt;</c>, а /health и /api/v1/discover остаются открытыми:
///   /health            — «ok» без данных и без токена (проверка, что порт жив)
///   /api/v1/discover   — <see cref="SmDiscover"/>: кто это и нужен ли ключ (для поиска серверов в сети), без токена
///   /api/v1/info       — <see cref="SmInfo"/>: версия, машина, источник, состояние модулей
///   /api/v1/tree       — <see cref="SmTreeEnvelope"/>: дерево датчиков с ЧИСЛОВЫМИ значениями
/// Имена, типы и идентификаторы датчиков те же, что у локального источника pawn, поэтому удалённая
/// вкладка отрисовывается тем же кодом, что и локальная.
/// </summary>
public static class SmProtocol
{
    public const int Version = 1;
    public const int DefaultPort = 8086;
    public const string DiscoverPath = "/api/v1/discover";

    /// Узнаёт SM-server по полю <c>server</c>: "SystemMonitor.Server" (Windows) или "sm-server-linux" (Linux).
    public static bool IsServerId(string? id) =>
        !string.IsNullOrEmpty(id) &&
        (id.StartsWith("SystemMonitor.Server", StringComparison.Ordinal) || id.StartsWith("sm-server", StringComparison.Ordinal));

    /// Сервер, чьи данные старше этого, клиент считает молчащим (сборщик завис), хотя порт отвечает.
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(10);

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };
}

/// <summary>
/// Ответ <c>/api/v1/discover</c> — минимум, нужный клиенту, чтобы опознать SM-server при сканировании сети.
/// Отдаётся без токена; ни датчиков, ни сведений об ОС здесь нет.
/// </summary>
public sealed class SmDiscover
{
    public int Protocol { get; set; } = SmProtocol.Version;
    /// "SystemMonitor.Server" у Windows-сервера, "sm-server-linux" у Linux-сервера (как и в <see cref="SmInfo.Server"/>);
    /// клиент принимает значение через <see cref="SmProtocol.IsServerId"/>.
    public string Server { get; set; } = "SystemMonitor.Server";
    public string Version { get; set; } = "";
    public string Machine { get; set; } = "";
    /// true — для /api/v1/info и /api/v1/tree нужен ключ (токен).
    public bool AuthRequired { get; set; }
}

/// <summary>Ответ <c>/api/v1/tree</c>.</summary>
public sealed class SmTreeEnvelope
{
    public int Protocol { get; set; } = SmProtocol.Version;
    public string Machine { get; set; } = "";
    /// Unix-время (секунды), когда сборщик снял это дерево.
    public long CollectedAt { get; set; }
    /// Номер снимка: растёт на единицу за каждый опрос железа.
    public long Seq { get; set; }
    public List<HardwareDto> Hardware { get; set; } = new();
}

/// <summary>Ответ <c>/api/v1/info</c>.</summary>
public sealed class SmInfo
{
    public int Protocol { get; set; } = SmProtocol.Version;
    public string Server { get; set; } = "SystemMonitor.Server";
    public string Version { get; set; } = "";
    public string Machine { get; set; } = "";
    public string Os { get; set; } = "";
    public bool Elevated { get; set; }
    /// Источник датчиков на сервере, например "native+pawn".
    public string Source { get; set; } = "";
    public int IntervalMs { get; set; }
    public bool PawnioDriver { get; set; }
    public long UptimeS { get; set; }
    public long CollectedAt { get; set; }
    public List<SmModuleInfo> Modules { get; set; } = new();
}

public sealed class SmModuleInfo
{
    public string Id { get; set; } = "";
    /// active | not_applicable | disabled | failed | pending
    public string Status { get; set; } = "";
    public string Detail { get; set; } = "";
    public int Sensors { get; set; }
}
