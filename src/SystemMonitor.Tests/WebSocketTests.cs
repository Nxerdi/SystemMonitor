using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using SystemMonitor;
using Xunit;

namespace SystemMonitor.Tests;

public class WebSocketTests : IClassFixture<AppFactory>
{
    private readonly AppFactory _f;

    public WebSocketTests(AppFactory f) => _f = f;

    [Fact]
    public async Task Ws_HelloContainsConfigSnapshotHistory_ThenTicksFlow()
    {
        var http = _f.CreateClient();
        // ensure collector produced data before connecting
        await http.GetFromJsonAsync<object>("/api/system");

        var wsClient = _f.Server.CreateWebSocketClient();
        using var ws = await wsClient.ConnectAsync(new Uri(_f.Server.BaseAddress, "/ws"), CancellationToken.None);
        Assert.Equal(WebSocketState.Open, ws.State);

        string buffer = "";
        var deadline = DateTime.UtcNow.AddSeconds(15);
        bool sawHello = false, sawTick = false;

        while (DateTime.UtcNow < deadline && !(sawHello && sawTick))
        {
            var seg = new ArraySegment<byte>(new byte[512 * 1024]);
            var res = await ws.ReceiveAsync(seg, CancellationToken.None);
            if (res.MessageType == WebSocketMessageType.Close) break;
            buffer += Encoding.UTF8.GetString(seg.Array!, 0, res.Count);

            if (!sawHello && buffer.Contains("\"type\":\"hello\""))
            {
                sawHello = true;
                Assert.Contains("\"config\"", buffer);
                Assert.Contains("\"thresholds\"", buffer);
                Assert.Contains("\"history\"", buffer);
            }
            if (!sawTick && buffer.Contains("\"type\":\"tick\""))
            {
                sawTick = true;
                Assert.Contains("\"cpu\"", buffer);
                Assert.Contains("\"gpus\"", buffer);
            }
        }

        Assert.True(sawHello, "hello frame not received");
        Assert.True(sawTick, "tick frames not received");
    }

    [Fact]
    public async Task Ws_NonWebSocketRequest_Returns400()
    {
        var client = _f.CreateClient();
        var res = await client.GetAsync("/ws");
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, res.StatusCode);
    }
}
