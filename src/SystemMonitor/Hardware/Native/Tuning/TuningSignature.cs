using System.Security.Cryptography;
using System.Text;

namespace SystemMonitor.Hardware.Native.Tuning;

/// <summary>HMAC pairing: the control key is never sent over the monitoring connection.</summary>
public sealed class TuningSignature
{
    public const string Path = "/api/v1/gpu-control";
    public const string TimeHeader = "X-SM-Time";
    public const string NonceHeader = "X-SM-Nonce";
    public const string SignatureHeader = "X-SM-Signature";
    private readonly Dictionary<string, long> _seen = [];
    private readonly object _gate = new();
    public static string NewKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public static bool ValidKey(string? key) => key?.Length == 64 && key.All(Uri.IsHexDigit);
    public static string Sign(string key, string scope, string timestamp, string nonce, string body)
    {
        var payload = Encoding.UTF8.GetBytes($"sm-gpu-v1\n{scope}\n{timestamp}\n{nonce}\n{body}");
        return Convert.ToHexString(HMACSHA256.HashData(Convert.FromHexString(key), payload));
    }
    public static bool Matches(string expected, string? actual)
    {
        if (actual?.Length != 64) return false;
        try { return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(expected), Convert.FromHexString(actual)); }
        catch (FormatException) { return false; }
    }
    public bool Verify(string key, string timestamp, string nonce, string body, string signature, long now)
    {
        if (!ValidKey(key) || !long.TryParse(timestamp, out long time) || time < now - 60 || time > now + 60 ||
            nonce.Length != 32 || !nonce.All(Uri.IsHexDigit) || !Matches(Sign(key, "request", timestamp, nonce, body), signature)) return false;
        lock (_gate)
        {
            foreach (var expired in _seen.Where(p => p.Value < now - 120).Select(p => p.Key).ToArray()) _seen.Remove(expired);
            if (_seen.Count >= 4096 || !_seen.TryAdd(nonce, time)) return false;
            return true;
        }
    }
}
