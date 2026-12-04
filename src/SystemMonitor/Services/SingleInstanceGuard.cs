namespace SystemMonitor.Services;

/// <summary>
/// Защита от второго экземпляра приложения. Именованный Semaphore, а не Mutex: Main асинхронный,
/// после await он продолжается на другом потоке, а Mutex обязан освобождать тот поток, что его взял.
/// Если процесс упал, система закрывает дескриптор — следующий запуск берёт семафор без проблем.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private readonly Semaphore _sem;
    private bool _disposed;

    private SingleInstanceGuard(Semaphore sem)
    {
        _sem = sem;
    }

    /// Возвращает охранника, если мы первые; null — экземпляр с таким именем уже запущен.
    public static SingleInstanceGuard? TryAcquire(string name)
    {
        var sem = new Semaphore(1, 1, name);
        try
        {
            if (!sem.WaitOne(0))
            {
                sem.Dispose();
                return null;
            }
            return new SingleInstanceGuard(sem);
        }
        catch
        {
            sem.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _sem.Release(); } catch { }
        _sem.Dispose();
    }
}
