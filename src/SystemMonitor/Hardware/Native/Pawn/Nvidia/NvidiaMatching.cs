// Derived from LibreHardwareMonitor (https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), MPL-2.0
namespace SystemMonitor.Hardware.Native.Pawn.Nvidia;

public static class NvidiaMatching
{
    public static IReadOnlyDictionary<int, T> ByPciBus<T>(IReadOnlyList<NvidiaCard> cards,
        IEnumerable<(uint Bus, T Device)> nvmlDevices)
    {
        var byBus = nvmlDevices.GroupBy(x => x.Bus).ToDictionary(x => x.Key, x => x.First().Device);
        var result = new Dictionary<int, T>();
        foreach (var card in cards)
            if (card.PciBus is { } bus && byBus.TryGetValue(bus, out var device)) result[card.Index] = device;
        return result;
    }
}
