using System.Reflection;
using System.Runtime.InteropServices;
using SystemMonitor.Hardware.Native;
using Xunit;

namespace SystemMonitor.Tests;

/// <summary>
/// PDH роняло приложение примерно раз в двое суток
/// (AccessViolationException в PtrToStringUni, всегда из AddGpu).
///
/// Причина: буфер под массив значений был управляемым `byte[]`. PDH кладёт
/// в него не только структуры, но и имена экземпляров, а в поле name пишет
/// АБСОЛЮТНЫЙ адрес внутрь этого же буфера. Маршаллер закрепляет массив только
/// на время вызова — дальше сборщик мусора вправе его переместить, и сохранённые
/// адреса указывают в чужую память. Пока GC не сдвинет кучу между вызовом
/// и чтением, всё работает, поэтому падение выглядело случайным.
///
/// Тестом такое не воспроизвести (окна между вызовом и чтением больше нет),
/// поэтому здесь закреплено само решение: буфер обязан быть неуправляемым.
/// </summary>
public class NativePdhTests
{
    [Fact]
    public void FormattedCounterArray_TakesUnmanagedBuffer()
    {
        var import = typeof(PdhQuery)
            .GetMethod("PdhGetFormattedCounterArrayDouble", BindingFlags.NonPublic | BindingFlags.Static);

        Assert.NotNull(import);
        var buffer = import!.GetParameters()[^1];
        Assert.Equal(typeof(IntPtr), buffer.ParameterType);
    }

    [Fact]
    public void ReadFormatted_ReturnsNamedInstances()
    {
        // живая проверка разбора: счётчик процессоров есть на любой Windows,
        // прав администратора не требует. Проверяем и имена (тот самый указатель,
        // на котором процесс падал), и значения.
        using var query = new PdhQuery(@"\Processor Information(*)\% Processor Time");

        query.Collect();
        Thread.Sleep(1100);          // первый сбор только прогревает счётчик
        query.Collect();

        var values = query.ReadFormatted(0);

        Assert.NotEmpty(values);
        Assert.All(values, v =>
        {
            Assert.False(string.IsNullOrWhiteSpace(v.Instance));
            Assert.InRange(v.Double, 0.0, 100.0);
        });
        Assert.Contains(values, v => v.Instance.Contains("_Total"));
    }

    [Fact]
    public void ReadFormatted_UnknownCounterIsSurvivable()
    {
        // несуществующий счётчик не должен ни падать, ни бросать
        using var query = new PdhQuery(@"\NoSuchObject(*)\NoSuchCounter");

        query.Collect();
        query.Collect();

        Assert.Empty(query.ReadFormatted(0));
    }
}
