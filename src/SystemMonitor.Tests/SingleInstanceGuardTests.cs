using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

/// Имена в тестах уникальны: настоящее имя приложения здесь использовать нельзя, оно занято запущенным монитором.
public class SingleInstanceGuardTests
{
    private static string UniqueName() => @"Local\SM.Test." + Guid.NewGuid().ToString("N");

    [Fact]
    public void SecondAcquireFailsWhileFirstIsHeld()
    {
        var name = UniqueName();
        using var first = SingleInstanceGuard.TryAcquire(name);
        Assert.NotNull(first);
        Assert.Null(SingleInstanceGuard.TryAcquire(name));
    }

    [Fact]
    public void AcquireSucceedsAgainAfterDispose()
    {
        var name = UniqueName();
        var first = SingleInstanceGuard.TryAcquire(name);
        Assert.NotNull(first);
        first.Dispose();

        using var second = SingleInstanceGuard.TryAcquire(name);
        Assert.NotNull(second);
    }

    [Fact]
    public void DifferentNamesDoNotConflict()
    {
        using var first = SingleInstanceGuard.TryAcquire(UniqueName());
        using var second = SingleInstanceGuard.TryAcquire(UniqueName());
        Assert.NotNull(first);
        Assert.NotNull(second);
    }

    [Fact]
    public void DoubleDisposeIsHarmless()
    {
        var guard = SingleInstanceGuard.TryAcquire(UniqueName());
        Assert.NotNull(guard);
        guard.Dispose();
        guard.Dispose();
    }

    [Fact]
    public async Task ReleaseFromAnotherThreadWorks()
    {
        // Main асинхронный: освобождать охранника может не тот поток, что его взял
        var name = UniqueName();
        var guard = SingleInstanceGuard.TryAcquire(name);
        Assert.NotNull(guard);
        await Task.Run(() => guard.Dispose());

        using var again = SingleInstanceGuard.TryAcquire(name);
        Assert.NotNull(again);
    }
}
