using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using SystemMonitor.Configuration;
using SystemMonitor.Services;
using Xunit;

namespace SystemMonitor.Tests;

/// Зависший клиент не должен блокировать поток сбора: кадры уходят через ограниченную очередь и писателя с таймаутом.
public class BroadcastServiceTests
{
    private static BroadcastService Make() =>
        new(new TabRegistry(new AppConfig()), () => new object());

    private static async Task WaitUntil(Func<bool> cond, int ms = 3000)
    {
        var sw = Stopwatch.StartNew();
        while (!cond() && sw.ElapsedMilliseconds < ms) await Task.Delay(10);
        Assert.True(cond(), "условие не выполнилось за отведённое время");
    }

    private static int[] Numbers(IEnumerable<string> frames) =>
        frames.Select(s => int.Parse(Regex.Match(s, "\"n\":(\\d+)").Groups[1].Value)).ToArray();

    private sealed class FakeSocket : WebSocket
    {
        private volatile bool _aborted;
        private int _calls;

        /// отправка не завершается никогда (пока не сработает токен отмены)
        public volatile bool StuckForever;
        /// если задан — ПЕРВАЯ отправка ждёт этого события (остальные проходят сразу)
        public ManualResetEventSlim? FirstSendGate;
        public readonly ConcurrentQueue<string> Sent = new();
        public bool Aborted => _aborted;

        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State => _aborted ? WebSocketState.Aborted : WebSocketState.Open;
        public override string? SubProtocol => null;
        public override void Abort() => _aborted = true;
        public override void Dispose() { }

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken ct)
        {
            _aborted = true;
            return Task.CompletedTask;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken ct) =>
            CloseAsync(closeStatus, statusDescription, ct);

        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken ct) =>
            throw new NotSupportedException();

        public override async Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType type, bool endOfMessage, CancellationToken ct)
        {
            var n = Interlocked.Increment(ref _calls);
            if (StuckForever) await Task.Delay(Timeout.Infinite, ct);
            if (n == 1 && FirstSendGate != null) await Task.Run(() => FirstSendGate.Wait(ct), ct);
            Sent.Enqueue(Encoding.UTF8.GetString(buffer.Array!, buffer.Offset, buffer.Count));
        }
    }

    [Fact]
    public void StuckClientDoesNotBlockPublisher()
    {
        var svc = Make();
        var fake = new FakeSocket { StuckForever = true };
        svc.Register(fake, "local", out var id);
        svc.StartWriter(id);

        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 500; i++) svc.PublishGameMode(new { n = i });

        Assert.True(sw.ElapsedMilliseconds < 1000, $"публикация заняла {sw.ElapsedMilliseconds} мс");
    }

    [Fact]
    public async Task StuckClientIsDroppedAfterSendTimeout()
    {
        var svc = Make();
        svc.SendTimeout = TimeSpan.FromMilliseconds(200);
        var fake = new FakeSocket { StuckForever = true };
        svc.Register(fake, "local", out var id);
        svc.StartWriter(id);

        svc.PublishGameMode(new { n = 1 });

        await WaitUntil(() => svc.ConnectedCount == 0);
        await WaitUntil(() => fake.Aborted);
    }

    [Fact]
    public async Task HealthyClientGetsMessagesInOrder()
    {
        var svc = Make();
        var fake = new FakeSocket();
        svc.Register(fake, "local", out var id);
        svc.StartWriter(id);

        for (var i = 0; i < 5; i++) svc.PublishGameMode(new { n = i });

        await WaitUntil(() => fake.Sent.Count == 5);
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, Numbers(fake.Sent));
    }

    [Fact]
    public async Task SlowClientIsDisconnectedOnOverflowInsteadOfSilentlyLosingFrames()
    {
        var svc = Make();
        svc.SendTimeout = TimeSpan.FromSeconds(30);
        using var gate = new ManualResetEventSlim(false);
        var fake = new FakeSocket { FirstSendGate = gate };
        svc.Register(fake, "local", out var id);
        svc.StartWriter(id);
        try
        {
            // одна отправка «в полёте» (ждёт gate) + очередь на 32 кадра; дальше клиент не успевает за потоком
            for (var i = 0; i < 100; i++) svc.PublishGameMode(new { n = i });

            // потерянное молча «тревога снята» оставило бы тревогу активной: вместо этого клиент отключается,
            // дашборд переподключится и получит hello с актуальным состоянием
            Assert.Equal(0, svc.ConnectedCount);
            await WaitUntil(() => fake.Aborted);
        }
        finally
        {
            gate.Set();
        }
    }

    [Fact]
    public void ClientThatKeepsUpIsNeverDisconnected()
    {
        var svc = Make();
        var fake = new FakeSocket();
        svc.Register(fake, "local", out var id);
        svc.StartWriter(id);

        // 30 кадров помещаются в очередь, даже если писатель ещё не успел их разобрать
        for (var i = 0; i < 30; i++) svc.PublishGameMode(new { n = i });

        Assert.Equal(1, svc.ConnectedCount);
        Assert.False(fake.Aborted);
    }

    [Fact]
    public async Task RemoveStopsDelivery()
    {
        var svc = Make();
        var fake = new FakeSocket();
        svc.Register(fake, "local", out var id);
        svc.StartWriter(id);

        svc.PublishGameMode(new { n = 1 });
        await WaitUntil(() => fake.Sent.Count == 1);
        svc.Remove(id, "test");
        svc.PublishGameMode(new { n = 2 });
        await Task.Delay(150);

        Assert.Single(fake.Sent);
        Assert.Equal(0, svc.ConnectedCount);
    }

    [Fact]
    public void CloseTabDoesNotBlockOnStuckClient()
    {
        var svc = Make();
        var fake = new FakeSocket { StuckForever = true };
        svc.Register(fake, "t1", out var id);
        svc.StartWriter(id);
        svc.PublishGameMode(new { n = 1 });

        var sw = Stopwatch.StartNew();
        svc.CloseTab("t1");

        Assert.True(sw.ElapsedMilliseconds < 1000, $"CloseTab занял {sw.ElapsedMilliseconds} мс");
        Assert.Equal(0, svc.ConnectedCount);
    }
}
