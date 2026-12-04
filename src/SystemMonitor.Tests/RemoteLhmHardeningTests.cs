using System.Net;
using System.Net.Sockets;
using System.Text;
using SystemMonitor.Hardware;
using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

/// Клиент чужого LHM-сервера: редиректы не выполняются, размер ответа ограничен.
public class RemoteLhmHardeningTests
{
    // игрушечный HTTP-сервер на loopback: отдаёт заготовленный ответ на каждое соединение
    private static (int Port, IDisposable Stop) Serve(Func<string> responseFactory)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _ = Task.Run(async () =>
        {
            while (true)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(); }
                catch { return; }
                _ = Task.Run(async () =>
                {
                    using (client)
                    {
                        try
                        {
                            var stream = client.GetStream();
                            var buf = new byte[4096];
                            var read = 0;
                            while (read < buf.Length)
                            {
                                var n = await stream.ReadAsync(buf.AsMemory(read));
                                if (n == 0) break;
                                read += n;
                                if (Encoding.ASCII.GetString(buf, 0, read).Contains("\r\n\r\n")) break;
                            }
                            var bytes = Encoding.ASCII.GetBytes(responseFactory());
                            await stream.WriteAsync(bytes);
                            await stream.FlushAsync();
                        }
                        catch { }
                    }
                });
            }
        });
        return (port, new StopHandle(listener));
    }

    private sealed class StopHandle(TcpListener l) : IDisposable
    {
        public void Dispose() => l.Stop();
    }

    private static string Ok()
    {
        var body = "{\"Children\":[]}";
        return $"HTTP/1.1 200 OK\r\nConnection: close\r\nContent-Length: {body.Length}\r\n\r\n{body}";
    }

    private static string Redirect(int port) =>
        $"HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:{port}/data.json\r\nConnection: close\r\nContent-Length: 0\r\n\r\n";

    [Fact]
    public async Task ControlServerIsOnline()
    {
        var (port, stop) = Serve(Ok);
        using var _ = stop;
        using var src = new RemoteLhmSource("t", $"http://127.0.0.1:{port}");
        await src.UpdateAsync(CancellationToken.None);
        Assert.True(src.Online);
    }

    private static string RedirectTo(string location) =>
        $"HTTP/1.1 302 Found\r\nLocation: {location}\r\nConnection: close\r\nContent-Length: 0\r\n\r\n";

    [Fact]
    public async Task RedirectToAnotherHostIsNotFollowed()
    {
        var (portB, stopB) = Serve(Ok);
        using var _b = stopB;
        // имя localhost отличается от 127.0.0.1 — для клиента это другой хост
        var (portA, stopA) = Serve(() => RedirectTo($"http://localhost:{portB}/data.json"));
        using var _a = stopA;
        using var src = new RemoteLhmSource("t", $"http://127.0.0.1:{portA}");
        await src.UpdateAsync(CancellationToken.None);
        Assert.False(src.Online);
    }

    [Fact]
    public async Task RedirectWithinTheSameHostIsFollowed()
    {
        var (portB, stopB) = Serve(Ok);
        using var _b = stopB;
        var (portA, stopA) = Serve(() => Redirect(portB));   // тот же хост 127.0.0.1, другой порт
        using var _a = stopA;
        using var src = new RemoteLhmSource("t", $"http://127.0.0.1:{portA}");
        await src.UpdateAsync(CancellationToken.None);
        Assert.True(src.Online);
    }

    [Fact]
    public async Task RedirectLoopIsStopped()
    {
        var self = new int[1];
        var (port, stop) = Serve(() => RedirectTo($"http://127.0.0.1:{self[0]}/data.json"));
        self[0] = port;
        using var _ = stop;
        using var src = new RemoteLhmSource("t", $"http://127.0.0.1:{port}");
        await src.UpdateAsync(CancellationToken.None);
        Assert.False(src.Online);
    }

    [Fact]
    public async Task OversizedBodyIsRejected()
    {
        var pad = new string('a', RemoteLhmSource.MaxBodyBytes + 1024);
        var body = "{\"Children\":[],\"pad\":\"" + pad + "\"}";
        var (port, stop) = Serve(() => $"HTTP/1.1 200 OK\r\nConnection: close\r\nContent-Length: {body.Length}\r\n\r\n{body}");
        using var _ = stop;
        using var src = new RemoteLhmSource("t", $"http://127.0.0.1:{port}");
        await src.UpdateAsync(CancellationToken.None);
        Assert.False(src.Online);
    }

    [Fact]
    public async Task ProbeFollowsSameHostRedirectAndRejectsOtherHost()
    {
        var (portB, stopB) = Serve(Ok);
        using var _b = stopB;
        var (portA, stopA) = Serve(() => Redirect(portB));
        using var _a = stopA;
        var same = await RemoteManagerService.ProbeAsync($"http://127.0.0.1:{portA}", CancellationToken.None);
        Assert.True(same.Ok);

        var (portB2, stopB2) = Serve(Ok);
        using var _b2 = stopB2;
        var (portA2, stopA2) = Serve(() => RedirectTo($"http://localhost:{portB2}/data.json"));
        using var _a2 = stopA2;
        var other = await RemoteManagerService.ProbeAsync($"http://127.0.0.1:{portA2}", CancellationToken.None);
        Assert.False(other.Ok);
        Assert.Equal("HTTP 302", other.Detail);
    }
}
