namespace SystemMonitor.Central;

public static class PortRate
{
    public static double? BitsPerSecond(bool link, double elapsed, double counter, double? previous)
        => link && elapsed is > 0 and < 60 && previous.HasValue && double.IsFinite(counter) && double.IsFinite(previous.Value) && counter >= previous.Value
            ? (counter - previous.Value) * 8 / elapsed : null;
}
