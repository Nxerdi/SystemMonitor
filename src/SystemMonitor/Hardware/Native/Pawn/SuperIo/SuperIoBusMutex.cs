// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.SuperIo;

internal sealed class SuperIoBusMutex : IDisposable
{
    private const string Name = @"Global\Access_ISABUS.HTP.Method";
    private readonly Mutex? _mutex;
    public bool Acquired { get; }

    public SuperIoBusMutex(int timeoutMs)
    {
        try { _mutex = new Mutex(false, Name); }
        catch (UnauthorizedAccessException)
        {
            try { _mutex = Mutex.OpenExisting(Name); } catch { }
        }
        catch { }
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
