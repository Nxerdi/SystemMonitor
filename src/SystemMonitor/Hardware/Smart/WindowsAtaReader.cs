using System.Management;
using System.Runtime.Versioning;
using SystemMonitor.Models;
using SystemMonitor.Services;

namespace SystemMonitor.Hardware.Smart;

internal sealed class WindowsAtaReader
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);
    private readonly object _wmiGate = new();
    private Dictionary<int, AtaDrive> _wmi = new();
    private DateTime _wmiAt = DateTime.MinValue;

    // ---------------- WMI (root\WMI, ATA) ----------------

    internal sealed class AtaDrive
    {
        public int Index;
        public string? Serial;
        public bool? PredictFailure;
        public List<SmartAttribute> Attributes = new();
    }

    [SupportedOSPlatform("windows")]
    internal AtaDrive? TryGetAta(int driveIndex)
    {
        lock (_wmiGate)
        {
            if (DateTime.UtcNow - _wmiAt > CacheTtl)
            {
                try { _wmi = ScanAta(); }
                catch (Exception ex) { AppLog.Debug($"SMART WMI scan failed: {ex.Message}"); _wmi = new(); }
                _wmiAt = DateTime.UtcNow;
            }
            return _wmi.TryGetValue(driveIndex, out var d) ? d : null;
        }
    }

    [SupportedOSPlatform("windows")]
    private static Dictionary<int, AtaDrive> ScanAta()
    {
        var drives = new Dictionary<int, AtaDrive>();
        // физические диски: индекс + PNPDeviceID (якорь для сопоставления с InstanceName)
        var pnp = new List<(int Index, string Pnp, string? Serial)>();
        using (var searcher = new ManagementObjectSearcher(
                   "SELECT Index, PNPDeviceID, SerialNumber FROM Win32_DiskDrive"))
        {
            foreach (var o in searcher.Get().Cast<ManagementBaseObject>())
            {
                using (o)
                {
                    if (o["Index"] == null) continue;
                    pnp.Add((Convert.ToInt32(o["Index"]),
                             (o["PNPDeviceID"] as string ?? "").Trim(),
                             (o["SerialNumber"] as string)?.Trim()));
                }
            }
        }
        if (pnp.Count == 0) return drives;

        var data = QueryVendorSpecific("MSStorageDriver_FailurePredictData");
        var thresholds = QueryVendorSpecific("MSStorageDriver_FailurePredictThresholds");
        var status = QueryPredictStatus();

        foreach (var (index, pnpId, serial) in pnp)
        {
            var instance = MatchInstance(data.Keys, pnpId);
            if (instance == null) continue;
            var attrs = AtaSmart.Parse(data[instance], MatchInstance(thresholds.Keys, pnpId) is string t ? thresholds[t] : null);
            if (attrs.Count == 0) continue;
            drives[index] = new AtaDrive
            {
                Index = index,
                Serial = serial,
                PredictFailure = MatchInstance(status.Keys, pnpId) is string s ? status[s] : null,
                Attributes = attrs
            };
        }
        return drives;
    }

    /// InstanceName обычно = PNPDeviceID + "_0" в другом регистре.
    internal static string? MatchInstance(IEnumerable<string> instances, string pnpId)
    {
        if (string.IsNullOrEmpty(pnpId)) return null;
        foreach (var inst in instances)
        {
            if (inst.StartsWith(pnpId, StringComparison.OrdinalIgnoreCase)) return inst;
            var trimmed = inst.EndsWith("_0", StringComparison.Ordinal) ? inst[..^2] : inst;
            if (string.Equals(trimmed, pnpId, StringComparison.OrdinalIgnoreCase)) return inst;
        }
        return null;
    }

    [SupportedOSPlatform("windows")]
    private static Dictionary<string, byte[]> QueryVendorSpecific(string wmiClass)
    {
        var map = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var searcher = new ManagementObjectSearcher(new SelectQuery($"SELECT * FROM {wmiClass}"))
            {
                Scope = new ManagementScope(@"\\.\root\WMI")
            };
            foreach (var o in searcher.Get().Cast<ManagementBaseObject>())
            {
                using (o)
                {
                    var name = o["InstanceName"] as string;
                    if (name == null || o["VendorSpecific"] is not byte[] buf) continue;
                    map[name] = buf;
                }
            }
        }
        catch (ManagementException ex)
        {
            AppLog.Debug($"{wmiClass}: {ex.Message}");
        }
        catch (UnauthorizedAccessException)
        {
            AppLog.Debug($"{wmiClass}: access denied (нужны права администратора)");
        }
        return map;
    }

    [SupportedOSPlatform("windows")]
    private static Dictionary<string, bool> QueryPredictStatus()
    {
        var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var searcher = new ManagementObjectSearcher(new SelectQuery("SELECT * FROM MSStorageDriver_FailurePredictStatus"))
            {
                Scope = new ManagementScope(@"\\.\root\WMI")
            };
            foreach (var o in searcher.Get().Cast<ManagementBaseObject>())
            {
                using (o)
                {
                    if (o["InstanceName"] is not string name) continue;
                    map[name] = o["PredictFailure"] is bool b && b;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Debug($"MSStorageDriver_FailurePredictStatus: {ex.Message}");
        }
        return map;
    }
}
