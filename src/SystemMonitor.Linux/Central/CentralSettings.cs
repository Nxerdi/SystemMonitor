using System.Text.Json;
using SystemMonitor.Api;

namespace SystemMonitor.Central;

public sealed class CentralSettings
{
    public bool Enabled { get; set; } = true;
    public bool TelegramEnabled { get; set; } = false;
    public long ChatId { get; set; } = 0;
    public double CpuTemperature { get; set; } = 80;
    public double GpuTemperature { get; set; } = 80;
    public double CpuLoad { get; set; } = 80;
    public double NetworkLoad { get; set; } = 70;
    public int RetentionDays { get; set; } = 365;
    public long WanCapacityBps { get; set; } = 1_000_000_000;
    public string RouterHost { get; set; } = "";
    public string RouterKey { get; set; } = "/var/lib/systemmonitor/router_ed25519";
    public string RouterKnownHosts { get; set; } = "/etc/systemmonitor/router_known_hosts";
    public string[] Ports { get; set; } = ["lan2", "lan3", "lan4", "wan"];
    public string VpnHost { get; set; } = "";
    public int VpnPort { get; set; } = 443;
    public bool VpnEnabled { get; set; } = false;
    public bool DuplicateIpEnabled { get; set; } = false;
    public string ArpSnapshotPath { get; set; } = "/var/lib/systemmonitor/arp-observations.json";
}

public sealed class CentralSettingsStore
{
    private readonly object _gate = new();
    private readonly string _path;
    public CentralSettings Value { get; private set; }
    public CentralSettingsStore()
    {
        _path = Environment.GetEnvironmentVariable("SM_CENTRAL_CONFIG") ?? "/etc/systemmonitor/central.json";
        Value = File.Exists(_path) ? JsonSerializer.Deserialize<CentralSettings>(File.ReadAllText(_path), JsonOpts.Default) ?? new() : new();
    }
    public void SaveRouter(string host, long capacity, string knownHosts)
    {
        lock (_gate)
        {
            var next = JsonSerializer.Deserialize<CentralSettings>(JsonSerializer.Serialize(Value, JsonOpts.Default), JsonOpts.Default)!;
            next.RouterHost = host;
            next.WanCapacityBps = capacity;
            next.RouterKnownHosts = knownHosts;
            IntegrationSetup.Save(_path, next);
            Value = next;
        }
    }
    public void Update(double cpuTemperature, double gpuTemperature, double cpuLoad, double networkLoad, bool telegramEnabled, string? vpnHost = null, int? vpnPort = null, bool? vpnEnabled = null, bool? duplicateIpEnabled = null)
    {
        if (!double.IsFinite(cpuTemperature) || cpuTemperature is < 30 or > 110 || !double.IsFinite(gpuTemperature) || gpuTemperature is < 30 or > 110 ||
            !double.IsFinite(cpuLoad) || cpuLoad is < 1 or > 100 || !double.IsFinite(networkLoad) || networkLoad is < 1 or > 100)
            throw new ArgumentException("Температуры: 30…110 °C; нагрузка: 1…100%.");
        if (vpnHost is not null && (vpnHost.Length > 253 || Uri.CheckHostName(vpnHost) == UriHostNameType.Unknown) || vpnPort is < 1 or > 65535)
            throw new ArgumentException("Укажите имя/IP VPN-сервера и порт 1…65535.");
        lock (_gate)
        {
            var next = JsonSerializer.Deserialize<CentralSettings>(JsonSerializer.Serialize(Value, JsonOpts.Default), JsonOpts.Default)!;
            next.CpuTemperature = cpuTemperature; next.GpuTemperature = gpuTemperature; next.CpuLoad = cpuLoad; next.NetworkLoad = networkLoad; next.TelegramEnabled = telegramEnabled;
            next.VpnHost = vpnHost ?? next.VpnHost; next.VpnPort = vpnPort ?? next.VpnPort;
            next.VpnEnabled = vpnEnabled ?? next.VpnEnabled; next.DuplicateIpEnabled = duplicateIpEnabled ?? next.DuplicateIpEnabled;
            File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(next, JsonOpts.Indented));
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(_path + ".tmp", UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(_path + ".tmp", _path, true); Value = next;
        }
    }
}

public sealed record IncidentRow(long Id, string Key, string Host, string Ip, string Title, string Metric, long StartedAt, long? ResolvedAt, double? Value, double Threshold, string? Resolution = null);
public sealed record DeliveryRow(long Id, string Text, int Attempts, string Kind = "open", long IncidentId = 0, string Host = "", string Ip = "", string Title = "");
public sealed record RouterPort(string Name, string Label, bool Link, long SpeedBps, double? RxBps, double? TxBps, double? RxPercent, double? TxPercent);
