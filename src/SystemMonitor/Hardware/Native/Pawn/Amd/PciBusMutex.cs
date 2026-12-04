// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.Amd;

/// <summary>
/// Межпроцессный мьютекс обращений к PCI-шине (то же имя, что у LHM и другого мониторингового ПО).
/// Чтение SMN идёт через пару индекс/данные в конфигурационном пространстве PCI: два процесса одновременно
/// перебьют друг у друга индекс и получат чужие значения.
/// </summary>
internal sealed class PciBusMutex : IDisposable
{
    private const string Name = @"Global\Access_PCI";
    private readonly Mutex? _mutex;
    public bool Acquired { get; }

    public PciBusMutex(int timeoutMs)
    {
        try { _mutex = new Mutex(false, Name); }
        catch (UnauthorizedAccessException)
        {
            try { _mutex = Mutex.OpenExisting(Name); } catch { }
        }
        catch { }
        // Мьютекс создать нельзя — не блокируем чтение (как LHM): лучше значение, чем пустой датчик.
        if (_mutex is null) { Acquired = true; return; }
        try { Acquired = _mutex.WaitOne(timeoutMs); }
        catch (AbandonedMutexException) { Acquired = true; }
        catch { }
    }

    public void Dispose()
    {
        if (Acquired) try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
    }
}
