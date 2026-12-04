using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace SystemMonitor.Central;

public sealed record IpConflict(string Ip, string[] Macs);
public sealed record ArpReply(string Ip, string Mac);
public sealed record ArpScan(long CollectedAt, string Cidr, ArpReply[] Replies, string? Error);

public static class IpConflictDetector
{
    public static List<IpConflict> Detect(IEnumerable<(string Ip, string Mac)> replies)
    {
        var groups = new Dictionary<string, HashSet<string>>();
        foreach (var (rawIp, rawMac) in replies)
        {
            if (!IPAddress.TryParse(rawIp?.Trim(), out var address) || address.AddressFamily != AddressFamily.InterNetwork) continue;
            byte first = address.GetAddressBytes()[0];
            if (first == 0 || first == 127 || first >= 224) continue;
            string? mac = NormalizeMac(rawMac); if (mac is null) continue;
            string ip = address.ToString();
            if (!groups.TryGetValue(ip, out var macs)) groups[ip] = macs = new(StringComparer.Ordinal);
            macs.Add(mac);
        }
        return groups.Where(p => p.Value.Count > 1).OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => new IpConflict(p.Key, p.Value.Order(StringComparer.Ordinal).ToArray())).ToList();
    }
    // Drafted by local Strata; reviewed for mixed separators and invariant case conversion.
    public static string? NormalizeMac(string? mac)
    {
        if (mac is null) return null;
        mac = mac.Trim();
        if (!Regex.IsMatch(mac, "^(?:([0-9a-fA-F]{2}:){5}[0-9a-fA-F]{2}|([0-9a-fA-F]{2}-){5}[0-9a-fA-F]{2})$")) return null;
        var parts = mac.Replace('-', ':').Split(':');
        if ((Convert.ToByte(parts[0], 16) & 1) == 1 || parts.All(p => p == "00")) return null;
        return string.Join(':', parts).ToLowerInvariant();
    }
}
