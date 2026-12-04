namespace SystemMonitor.Hardware.Native.Pawn;

/// <summary>
/// Модуль датчиков поверх PawnIO: одно семейство железа (Intel CPU, Super I/O, DIMM...).
/// Находится автоматически (<see cref="PawnHardwareSource"/> перебирает все неабстрактные
/// типы сборки с публичным конструктором без параметров) — регистрировать нигде не нужно.
///
/// Контракт:
///  - <see cref="TryOpen"/> определяет, ЕСТЬ ли у машины такое железо, и поднимает блоб.
///    false — «не моё»/недоступно; исключений наружу не бросать (источник их поймает,
///    но в журнале это будет ошибкой).
///  - <see cref="Update"/> вызывается ровно из одного потока раз в тик сборщика (~1 с);
///    читает железо и обновляет внутреннее состояние. Не блокироваться дольше ~50 мс.
///  - <see cref="Snapshot"/> отдаёт готовое дерево из последнего Update, без обращения к железу.
///  - Имена, типы и Identifier датчиков — ТЕ ЖЕ, что у LibreHardwareMonitor 0.9.6 для
///    этого же железа: весь остальной код (CompositeSource, TreeScanner, SnapshotBuilder,
///    алерты, история) разбирает их по именам и идентификаторам. См. README.md рядом.
/// </summary>
public interface IPawnSensorModule : IDisposable
{
    /// <summary>Короткий стабильный id для журнала: "intel-cpu", "superio".</summary>
    string Id { get; }

    bool TryOpen();

    void Update();

    IReadOnlyList<HardwareDto> Snapshot();
}
