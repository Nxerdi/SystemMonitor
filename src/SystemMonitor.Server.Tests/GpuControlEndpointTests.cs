using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using SystemMonitor.Hardware;
using SystemMonitor.Hardware.Native.Tuning;
using Xunit;

namespace SystemMonitor.Server.Tests;

public sealed class GpuControlEndpointTests
{
    [Fact]
    public async Task RealKestrelEnforcesOptInSignatureReplayAndNetworkReadOnlyContract()
    {
        var dir = Path.Combine(Path.GetTempPath(), "SM-GpuEndpoint-" + Guid.NewGuid().ToString("N"));
        var cfg = new ServerConfig { Listen = "127.0.0.1", Port = 0, Source = "mock", GpuControlEnabled = true,
            GpuControlKey = TuningSignature.NewKey(), GpuProfilesPath = Path.Combine(dir, "profiles.json"), RequireToken = true, Token = "monitor-token-0123456789" };
        var backend = new EmptyBackend();
        await using var app = ServerApp.Create([], cfg, false, _ => new MockHardwareSource(), () => backend);
        try
        {
            await app.StartAsync();
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client = new HttpClient { BaseAddress = new Uri(address) };
            using var unsigned = await client.PostAsync(TuningSignature.Path, new StringContent("{}"));
            Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);
            using var ordinaryPost = await client.PostAsync("/api/v1/tree", new StringContent("{}"));
            Assert.Equal(HttpStatusCode.MethodNotAllowed, ordinaryPost.StatusCode);
            using var monitoring = await client.GetAsync("/api/v1/info");
            Assert.Equal(HttpStatusCode.Unauthorized, monitoring.StatusCode);
            string body = "{\"operation\":\"state\"}", time = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(), nonce = Guid.NewGuid().ToString("N");
            HttpRequestMessage Request(string data = "{\"operation\":\"state\"}")
            {
                var request = new HttpRequestMessage(HttpMethod.Post, TuningSignature.Path) { Content = new StringContent(data, Encoding.UTF8, "application/json") };
                request.Headers.Add(TuningSignature.TimeHeader, time); request.Headers.Add(TuningSignature.NonceHeader, nonce);
                request.Headers.Add(TuningSignature.SignatureHeader, TuningSignature.Sign(cfg.GpuControlKey, "request", time, nonce, body));
                return request;
            }
            using var tampered = await client.SendAsync(Request("{\"operation\":\"restore\"}"));
            Assert.Equal(HttpStatusCode.Unauthorized, tampered.StatusCode);
            using var signed = await client.SendAsync(Request()); Assert.Equal(HttpStatusCode.OK, signed.StatusCode);
            var result = await signed.Content.ReadAsStringAsync();
            Assert.Contains("\"ok\":true", result);
            Assert.True(TuningSignature.Matches(TuningSignature.Sign(cfg.GpuControlKey, "response", time, nonce, result), signed.Headers.GetValues(TuningSignature.SignatureHeader).Single()));
            using var replay = await client.SendAsync(Request()); Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
            cfg.GpuControlEnabled = false;
            using var disabled = await client.PostAsync(TuningSignature.Path, new StringContent("{}"));
            Assert.Equal(HttpStatusCode.MethodNotAllowed, disabled.StatusCode);
            Assert.Equal(0, backend.Writes);
        }
        finally { await app.StopAsync(); }
        // app.DisposeAsync disposes the controller after the test returns.
    }
    private sealed class EmptyBackend : IGpuTuningBackend
    {
        public int Writes;
        public bool Elevated => true;
        public string? Conflict => null;
        public IReadOnlyList<TuningDevice> Read() => [];
        public void Apply(string gpuId, TuningSettings settings) { Writes++; }
        public void Restore(string gpuId, TuningDevice before) { Writes++; }
        public void Dispose() { }
    }
}
