using System.Net;
using System.Text.Json;
using SystemMonitor.Central;
using Xunit;

namespace SystemMonitor.Linux.Tests;

[Collection("env")]
public sealed class InfrastructureTests
{
    [Theory]
    [InlineData("192.168.2.100", true)]
    [InlineData("172.31.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("192.168.513", false)]
    [InlineData("::ffff:192.168.2.1", false)]
    public void IntegrationAcceptsCanonicalPrivateIpv4Only(string address, bool expected)
    {
        Assert.Equal(expected, IntegrationSetup.IsPrivateIp(address));
    }

    [Fact]
    public void ProxmoxSmartPreservesPhysicalDiskIdentityAndAtaAttributes()
    {
        using var document = JsonDocument.Parse("""
            {"health":"PASSED","attributes":[
              {"id":"  5","name":"Reallocated_Sector_Ct","value":100,"worst":98,"threshold":36,"raw":"2"},
              {"id":"  9","name":"Power_On_Hours","value":100,"worst":100,"threshold":0,"raw":"320"},
              {"id":"194","name":"Temperature_Celsius","value":68,"worst":59,"threshold":0,"raw":"32 (Min/Max 19/41)"}
            ]}
            """);
        var report = ProxmoxMonitor.ParseSmart(document.RootElement, new() { Id = "sda", Media = "SSD", HealthPct = 96 }, 1);
        Assert.Equal("sda", report.DiskId); Assert.True(report.FullSmartAvailable); Assert.False(report.PredictFailure);
        Assert.Equal(320, report.PowerOnHours); Assert.Equal(32, report.Temperature); Assert.Equal(96, report.HealthPct);
        Assert.Contains(report.Attributes, attribute => attribute.Id == 5 && attribute.Raw == 2 && attribute.Critical);
    }
    [Fact]
    public void SrbMinerKeepsAlgorithmsSeparateAndUnavailableSharesNull()
    {
        using var document = JsonDocument.Parse("""
            {"mining_time":10,"algorithms":[
              {"name":"a","shares":{"accepted":1,"rejected":2},"hashrate":{"1min":12,"15min":14,"gpu":{"gpu0":3,"total":4}},"gpu_compute_errors":{"gpu0":5}},
              {"name":"b","shares":{"stale":9},"hashrate":{"1min":18}}
            ]}
            """);
        var result = MiningMonitor.SrbMiner(document.RootElement);
        Assert.Equal(10, result.Uptime);
        Assert.Collection(result.Algorithms, first =>
        {
            Assert.Equal("a", first.Name); Assert.Equal(12, first.Hashrate); Assert.Equal(14, first.Average);
            Assert.Null(first.Stale); Assert.Equal(1, first.Accepted); Assert.Equal(2, first.Rejected);
            var worker = Assert.Single(first.Workers);
            Assert.Equal("gpu0", worker.MinerId); Assert.Equal(3, worker.Hashrate); Assert.Equal(5, worker.Errors);
        }, second =>
        {
            Assert.Equal("b", second.Name); Assert.Equal(18, second.Hashrate); Assert.Equal(9, second.Stale);
            Assert.Empty(second.Workers);
        });
        using var invalid = JsonDocument.Parse("""{"bad":1}""");
        Assert.Throws<JsonException>(() => MiningMonitor.SrbMiner(invalid.RootElement));
    }

    [Fact]
    public async Task ProxmoxSeparatesTokensAndRestrictsActionsToKnownNonTemplateGuests()
    {
        using var directory = new TempDir();
        var config = Path.Combine(directory.Path, "pve.json");
        File.WriteAllText(config, """
            {"url":"https://pve.invalid:8006","read_token":"fixture!read=abc","control_token":"fixture!operate=xyz",
             "guest_tabs":{"qemu/101":"remote-3"}}
            """);
        using var env = new EnvScope().Set("SM_PROXMOX_CONFIG", config);
        var transport = new ProxmoxFixture();
        var store = new IncidentStore(Path.Combine(directory.Path, "incidents.db"));
        using var monitor = new ProxmoxMonitor(store, transport);
        try
        {
            await monitor.Poll(100, default);
            Assert.Equal("remote-3", monitor.Status.Resources.Single(r => r.Id == "qemu/101").Tab);
            await monitor.History("qemu/101", default);
            await monitor.Tasks("node/pve", default);
            Assert.All(transport.Calls, call => Assert.Contains("fixture!read", call.Token));
            await Assert.ThrowsAsync<ArgumentException>(() => monitor.Action("qemu/101", "stop", false, default));
            await Assert.ThrowsAsync<ArgumentException>(() => monitor.Action("qemu/9002", "start", false, default));
            await Assert.ThrowsAsync<ArgumentException>(() => monitor.Action("qemu/101", "../config", true, default));
            await Assert.ThrowsAsync<ArgumentException>(() => monitor.Action("qemu/999", "start", false, default));
            await monitor.Action("qemu/101", "shutdown", false, default);
            await monitor.Action("lxc/102", "reboot", false, default);
            Assert.Equal("/api2/json/nodes/pve/lxc/102/status/reboot", transport.Calls.Last().Path);
            Assert.All(transport.Calls.Where(call => call.Method == HttpMethod.Post), call => Assert.Contains("fixture!operate", call.Token));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); }
    }

    private sealed class ProxmoxFixture : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Path, string Token)> Calls { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Calls.Add((request.Method, path, request.Headers.GetValues("Authorization").Single()));
            const string resources = """
                {"data":[{"id":"node/pve","type":"node","node":"pve","status":"online"},
                         {"id":"qemu/101","type":"qemu","node":"pve","vmid":101,"status":"running"},
                         {"id":"lxc/102","type":"lxc","node":"pve","vmid":102,"status":"running"},
                         {"id":"qemu/9002","type":"qemu","node":"pve","vmid":9002,"template":1}]}
                """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent(path.EndsWith("cluster/resources") ? resources : """{"data":[]}""")
            });
        }
    }
}
