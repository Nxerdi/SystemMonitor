using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using SystemMonitor.Monitoring;
using SystemMonitor.Models;

namespace SystemMonitor.Services;

/// Manages connected WebSocket clients and broadcasts snapshots.
public sealed class BroadcastService
{
    private sealed class Client
    {
        public required WebSocket Socket;
        public required Guid Id;
        public required string TabId;
        // исходящие кадры копятся здесь, а не отправляются из потока сбора: зависший клиент не должен его блокировать;
        // при переполнении кадры НЕ теряются молча (можно потерять «тревога снята»), а клиент отключается — см. SendTo
        public readonly Channel<byte[]> Outbox = Channel.CreateBounded<byte[]>(
            new BoundedChannelOptions(32) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });
        public readonly CancellationTokenSource Cts = new();
        public int Started;
    }

    private readonly ConcurrentDictionary<Guid, Client> _clients = new();
    private readonly TabRegistry _tabs;
    private readonly Func<object> _configPayloadProvider;

    /// Провайдер секции alerts для hello; ставится из DI после сборки контейнера.
    public Func<object>? AlertsPayloadProvider { get; set; }

    public int ConnectedCount => _clients.Count;

    /// Сколько ждём отправку одного кадра; клиент, не успевший за это время, отключается.
    internal TimeSpan SendTimeout { get; set; } = TimeSpan.FromSeconds(5);

    public BroadcastService(TabRegistry tabs, Func<object> configPayloadProvider)
    {
        _tabs = tabs;
        _configPayloadProvider = configPayloadProvider;
    }

    /// Called once per collector tick for a specific tab.
    public void PublishToTab(string tabId, SystemSnapshot snapshot)
    {
        // сериализуем только если у этой вкладки есть клиенты (раньше проверялись клиенты всех вкладок разом)
        if (!_clients.Values.Any(c => c.TabId == tabId)) return;
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { type = "tick", tab = tabId, snapshot }, Api.JsonOpts.Default);
        foreach (var c in _clients.Values)
            if (c.TabId == tabId) SendTo(c, payload);
    }

    /// <summary>Смена игрового режима — всем клиентам: объясняет, почему пропали температуры.</summary>
    public void PublishGameMode(object state)
    {
        if (_clients.IsEmpty) return;
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { type = "gamemode", state }, Api.JsonOpts.Default);
        foreach (var c in _clients.Values) SendTo(c, payload);
    }

    /// <summary>Тревога уходит всем клиентам: сработать могла и неактивная сейчас вкладка.</summary>
    public void PublishAlert(AlertEvent ev)
    {
        if (_clients.IsEmpty) return;
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { type = "alert", @event = ev }, Api.JsonOpts.Default);
        foreach (var c in _clients.Values) SendTo(c, payload);
    }

    /// Кадр уходит в очередь клиента: не блокирует и не бросает исключений. Клиент, у которого очередь переполнена, не
    /// успевает за потоком: молча выбросить кадр нельзя (потерянное «тревога снята» оставило бы её активной в дашборде),
    /// поэтому отключаем — дашборд переподключится и получит hello с актуальным состоянием.
    private void SendTo(Client c, byte[] payload)
    {
        if (c.Outbox.Writer.TryWrite(payload)) return;
        Remove(c.Id, "outbox overflow, client is too slow");
        try { c.Socket.Abort(); } catch { }
    }

    /// Запускает писателя клиента (один раз). Его стартуют после hello, чтобы кадры, накопленные
    /// между подключением и hello, ушли после него и по порядку.
    internal void StartWriter(Guid id)
    {
        if (_clients.TryGetValue(id, out var c) && Interlocked.CompareExchange(ref c.Started, 1, 0) == 0)
            _ = Task.Run(() => WriteLoopAsync(c));
    }

    private async Task WriteLoopAsync(Client c)
    {
        try
        {
            await foreach (var payload in c.Outbox.Reader.ReadAllAsync(c.Cts.Token))
            {
                if (c.Socket.State != WebSocketState.Open) break;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(c.Cts.Token);
                timeout.CancelAfter(SendTimeout);
                await c.Socket.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, timeout.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { }

        // цикл кончился не из-за Remove, а из-за таймаута или ошибки отправки — клиента отключаем
        if (!c.Cts.IsCancellationRequested)
        {
            Remove(c.Id, "send failed or timed out");
            try { c.Socket.Abort(); } catch { }
        }
    }

    /// Sends hello: config + latest snapshot + recent history of the requested tab.
    public async Task HelloAsync(WebSocket socket, string tabId, CancellationToken ct)
    {
        var tab = _tabs.Resolve(tabId) ?? _tabs.Resolve(null)!;
        tabId = tab.Id;
        var history = tab.History.SnapshotWindow();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            type = "hello",
            tab = tabId,
            config = _configPayloadProvider(),
            snapshot = tab.Bus.Latest,
            alerts = AlertsPayloadProvider?.Invoke(),
            history = history.Select(kv => new
            {
                key = kv.Key,
                unit = UnitOf(kv.Key),
                points = kv.Value.Select(p => new object?[] { p.Ts, p.Value })
            })
        }, Api.JsonOpts.Default);

        await socket.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, ct);

        // hello ушёл — теперь можно слать накопленные и новые кадры
        foreach (var c in _clients.Values)
            if (ReferenceEquals(c.Socket, socket)) { StartWriter(c.Id); break; }
    }

    private static string UnitOf(string key) => Units.ForMetricKey(key);

    public void Register(WebSocket socket, string tabId, out Guid id)
    {
        id = Guid.NewGuid();
        _clients[id] = new Client { Socket = socket, Id = id, TabId = tabId };
        AppLog.Info($"ws client connected to tab '{tabId}' ({_clients.Count} total)");
    }

    public void Remove(Guid id, string reason)
    {
        if (_clients.TryRemove(id, out var c))
        {
            try { c.Cts.Cancel(); } catch { }
            c.Outbox.Writer.TryComplete();
            AppLog.Info($"ws client disconnected: {reason} ({_clients.Count} remain)");
        }
    }

    /// Closes and drops all clients attached to a removed tab.
    public void CloseTab(string tabId)
    {
        foreach (var c in _clients.Values.Where(c => c.TabId == tabId).ToList())
        {
            Remove(c.Id, "tab removed");
            // закрываем в фоне и с таймаутом: зависший клиент не должен держать вызывающего
            var socket = c.Socket;
            _ = Task.Run(async () =>
            {
                using var cts = new CancellationTokenSource(SendTimeout);
                try { await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "tab removed", cts.Token); }
                catch { try { socket.Abort(); } catch { } }
            });
        }
    }

    /// Drains incoming frames until the peer closes.
    public async Task PumpUntilClosedAsync(WebSocket socket, Guid id, CancellationToken ct)
    {
        var buffer = new byte[1024];
        try
        {
            while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var res = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                if (res.MessageType == WebSocketMessageType.Close)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
                    break;
                }
            }
        }
        catch (WebSocketException) { }
        catch (OperationCanceledException) { }
        finally
        {
            Remove(id, "closed");
        }
    }
}
