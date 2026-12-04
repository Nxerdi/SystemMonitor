using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace SystemMonitor.Central;

public sealed class IncidentStore
{
    private readonly object _gate = new();
    private readonly string _connection;
    public IncidentStore(string? databasePath = null)
    {
        string path = databasePath ?? Environment.GetEnvironmentVariable("SM_INCIDENT_DB") ?? "/var/lib/systemmonitor/incidents.db";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _connection = new SqliteConnectionStringBuilder { DataSource = path }.ToString();
        using var db = Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS runtime(key TEXT PRIMARY KEY,state TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS incidents(id INTEGER PRIMARY KEY AUTOINCREMENT,key TEXT NOT NULL,host TEXT NOT NULL,ip TEXT NOT NULL,title TEXT NOT NULL,metric TEXT NOT NULL,started INTEGER NOT NULL,resolved INTEGER,value REAL,threshold REAL NOT NULL);
            CREATE UNIQUE INDEX IF NOT EXISTS active_incident ON incidents(key) WHERE resolved IS NULL;
            CREATE TABLE IF NOT EXISTS outbox(id INTEGER PRIMARY KEY AUTOINCREMENT,incident INTEGER NOT NULL,kind TEXT NOT NULL,text TEXT NOT NULL,created INTEGER NOT NULL,next_attempt INTEGER NOT NULL DEFAULT 0,attempts INTEGER NOT NULL DEFAULT 0,delivered INTEGER,last_error TEXT,message_id INTEGER,cancelled INTEGER,UNIQUE(incident,kind));
            CREATE INDEX IF NOT EXISTS incident_started ON incidents(started DESC);
            CREATE TABLE IF NOT EXISTS port_history(time INTEGER NOT NULL,port TEXT NOT NULL,rx REAL,tx REAL,link INTEGER,speed INTEGER,PRIMARY KEY(time,port));
            """;
        cmd.ExecuteNonQuery();
        cmd.CommandText = "SELECT count(*) FROM pragma_table_info('outbox') WHERE name='cancelled'";
        if ((long)cmd.ExecuteScalar()! == 0) { cmd.CommandText = "ALTER TABLE outbox ADD COLUMN cancelled INTEGER"; cmd.ExecuteNonQuery(); }
        cmd.CommandText = "SELECT count(*) FROM pragma_table_info('incidents') WHERE name='resolution'";
        if ((long)cmd.ExecuteScalar()! == 0) { cmd.CommandText = "ALTER TABLE incidents ADD COLUMN resolution TEXT"; cmd.ExecuteNonQuery(); }
        foreach (string column in new[] { "lease TEXT", "lease_until INTEGER NOT NULL DEFAULT 0" })
        {
            cmd.CommandText = "SELECT count(*) FROM pragma_table_info('outbox') WHERE name=$name";
            cmd.Parameters.Clear(); cmd.Parameters.AddWithValue("$name", column.Split(' ')[0]);
            if ((long)cmd.ExecuteScalar()! == 0) { cmd.Parameters.Clear(); cmd.CommandText = "ALTER TABLE outbox ADD COLUMN " + column; cmd.ExecuteNonQuery(); }
        }
    }
    private SqliteConnection Open() { var c = new SqliteConnection(_connection); c.Open(); return c; }
    public void ReconcileMonitoredTabs(IEnumerable<string> configured, long now)
    {
        var ids = configured.ToHashSet(StringComparer.Ordinal); ids.Add("local");
        foreach (var incident in List(true))
        {
            if (incident.Metric != "unavailable" && !incident.Metric.StartsWith("cpu.") && !incident.Metric.StartsWith("gpu")) continue;
            int colon = incident.Key.IndexOf(':'); if (colon <= 0) continue;
            string tab = incident.Key[..colon];
            if (tab != "router" && !ids.Contains(tab)) RetireTab(tab, now);
        }
    }
    public void RetireTab(string tab, long now)
    {
        lock (_gate)
        {
            using var db = Open(); using var tx = db.BeginTransaction(); using var cmd = db.CreateCommand(); cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE incidents SET resolved=$now,resolution='removed' WHERE instr(key,$prefix)=1 AND resolved IS NULL;
                UPDATE outbox SET cancelled=$now WHERE delivered IS NULL AND incident IN(SELECT id FROM incidents WHERE instr(key,$prefix)=1 AND resolution='removed');
                DELETE FROM runtime WHERE instr(key,$prefix)=1;
                """;
            cmd.Parameters.AddWithValue("$now", now); cmd.Parameters.AddWithValue("$prefix", tab + ":"); cmd.ExecuteNonQuery(); tx.Commit();
        }
    }
    public void Sample(string key, string host, string ip, string title, string metric, double? value, double threshold, double hysteresis, int onSeconds, int offSeconds, long now)
    {
        lock (_gate)
        {
            using var db = Open(); using var tx = db.BeginTransaction();
            using var get = db.CreateCommand(); get.Transaction = tx; get.CommandText = "SELECT state FROM runtime WHERE key=$key"; get.Parameters.AddWithValue("$key", key);
            var state = get.ExecuteScalar() is string json ? JsonSerializer.Deserialize<IncidentRuntime>(json)! : new IncidentRuntime();
            var change = IncidentTransition.Step(state, value, threshold, hysteresis, onSeconds, offSeconds, now);
            if (change == IncidentChange.Open)
            {
                using var cmd = db.CreateCommand(); cmd.Transaction = tx;
                cmd.CommandText = "INSERT INTO incidents(key,host,ip,title,metric,started,value,threshold) VALUES($k,$h,$ip,$title,$m,$time,$v,$t); SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("$k", key); cmd.Parameters.AddWithValue("$h", host); cmd.Parameters.AddWithValue("$ip", ip); cmd.Parameters.AddWithValue("$title", title); cmd.Parameters.AddWithValue("$m", metric);
                cmd.Parameters.AddWithValue("$time", state.StartedAt); cmd.Parameters.AddWithValue("$v", (object?)value ?? DBNull.Value); cmd.Parameters.AddWithValue("$t", threshold);
                long id = (long)cmd.ExecuteScalar()!;
                Enqueue(db, tx, id, "open", Message(id, host, ip, title, metric, value, threshold, state.StartedAt, null), now);
            }
            else if (change == IncidentChange.Resolve)
            {
                using var cmd = db.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = "UPDATE incidents SET resolved=$now,value=$v WHERE key=$key AND resolved IS NULL RETURNING id,started";
                cmd.Parameters.AddWithValue("$now", now); cmd.Parameters.AddWithValue("$v", (object?)value ?? DBNull.Value); cmd.Parameters.AddWithValue("$key", key);
                long id = 0, started = 0; using (var reader = cmd.ExecuteReader()) if (reader.Read()) { id = reader.GetInt64(0); started = reader.GetInt64(1); }
                if (id != 0)
                {
                    using var cancel = db.CreateCommand(); cancel.Transaction = tx;
                    cancel.CommandText = "UPDATE outbox SET cancelled=$now WHERE incident=$id AND kind LIKE 'reminder:%' AND delivered IS NULL";
                    cancel.Parameters.AddWithValue("$now", now); cancel.Parameters.AddWithValue("$id", id); cancel.ExecuteNonQuery();
                    Enqueue(db, tx, id, "resolve", Message(id, host, ip, title, metric, value, threshold, started, now), now);
                }
            }
            using var save = db.CreateCommand(); save.Transaction = tx; save.CommandText = "INSERT INTO runtime(key,state) VALUES($key,$s) ON CONFLICT(key) DO UPDATE SET state=$s";
            save.Parameters.AddWithValue("$key", key); save.Parameters.AddWithValue("$s", JsonSerializer.Serialize(state)); save.ExecuteNonQuery(); tx.Commit();
        }
    }
    public void Remind(string key, int seconds, long now)
    {
        seconds = Math.Max(60, seconds);
        lock (_gate)
        {
            using var db = Open(); using var tx = db.BeginTransaction(); using var cmd = db.CreateCommand(); cmd.Transaction = tx;
            cmd.CommandText = """
                SELECT i.id,i.host,i.ip,i.title,i.started,max(coalesce(o.delivered,o.created)),sum(CASE WHEN o.delivered IS NULL AND o.cancelled IS NULL THEN 1 ELSE 0 END)
                FROM incidents i JOIN outbox o ON o.incident=i.id WHERE i.key=$key AND i.resolved IS NULL GROUP BY i.id
                """;
            cmd.Parameters.AddWithValue("$key", key);
            long id, started; string host, ip, title;
            using (var r = cmd.ExecuteReader())
            {
                if (!r.Read() || r.GetInt64(6) > 0 || now - r.GetInt64(5) < seconds) return;
                id = r.GetInt64(0); host = r.GetString(1); ip = r.GetString(2); title = r.GetString(3); started = r.GetInt64(4);
            }
            string text = $"⏰ Напоминание: {title}\nХост: {host} ({ip})\nСвязь не восстановлена\nПродолжительность: {TimeSpan.FromSeconds(Math.Max(0, now - started)):d\\д\\ hh\\ч\\ mm\\м\\ ss\\с}\nID проблемы: {id}";
            Enqueue(db, tx, id, "reminder:" + now / seconds, text, now); tx.Commit();
        }
    }
    private static void Enqueue(SqliteConnection db, SqliteTransaction tx, long id, string kind, string text, long now)
    {
        using var cmd = db.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = "INSERT INTO outbox(incident,kind,text,created) VALUES($id,$kind,$text,$now)";
        cmd.Parameters.AddWithValue("$id", id); cmd.Parameters.AddWithValue("$kind", kind); cmd.Parameters.AddWithValue("$text", text); cmd.Parameters.AddWithValue("$now", now); cmd.ExecuteNonQuery();
    }
    public static string Message(long id, string host, string ip, string title, string metric, double? value, double threshold, long started, long? resolved)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Novosibirsk");
        string Time(long t) => TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(t), zone).ToString("dd.MM.yyyy HH:mm:ss");
        string heading = metric switch
        {
            "unavailable" => resolved is null ? $"Сервер {ip} недоступен" : $"Сервер {ip} снова в сети",
            "vpn.unavailable" => resolved is null ? $"Нет связи с VPN: {host}" : $"Связь с VPN восстановлена: {host}",
            "ip.duplicate" => resolved is null ? title : $"Дублирование IP {ip} устранено",
            _ => title
        };
        string current = value is null ? "нет данных" : value.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        string unit = metric.EndsWith("temperature") ? " °C" : metric == "cpu.load" || metric.StartsWith("net.") ? "%" : "";
        string details = metric is "unavailable" or "vpn.unavailable" or "ip.duplicate" ? "" : $"\nЗначение: {current}{unit}" + (resolved is null ? $"; порог: {threshold}{unit}" : "");
        return resolved is null
            ? $"❗ Проблема: {heading}\nВремя: {Time(started)}\nХост: {host} ({ip}){details}\nID проблемы: {id}"
            : $"✅ Исправлено: {heading}\nВремя: {Time(resolved.Value)}\nПродолжительность: {TimeSpan.FromSeconds(resolved.Value - started):d\\д\\ hh\\ч\\ mm\\м\\ ss\\с}\nХост: {host} ({ip}){details}\nID проблемы: {id}";
    }
    public List<IncidentRow> List(bool active, string? host = null, int limit = 200)
    {
        lock (_gate)
        {
            using var db = Open(); using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT id,key,host,ip,title,metric,started,resolved,value,threshold,resolution FROM incidents WHERE ($active=0 OR resolved IS NULL) AND ($host='' OR ip=$host) ORDER BY id DESC LIMIT $limit";
            cmd.Parameters.AddWithValue("$active", active ? 1 : 0); cmd.Parameters.AddWithValue("$host", host ?? ""); cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 2000));
            using var r = cmd.ExecuteReader(); var rows = new List<IncidentRow>();
            while (r.Read()) rows.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetInt64(6), r.IsDBNull(7) ? null : r.GetInt64(7), r.IsDBNull(8) ? null : r.GetDouble(8), r.GetDouble(9), r.IsDBNull(10) ? null : r.GetString(10)));
            return rows;
        }
    }
    public DeliveryRow? Next(long now)
    {
        lock (_gate)
        {
            using var db = Open(); using var c = db.CreateCommand(); c.CommandText = "SELECT o.id,o.text,o.attempts,o.next_attempt,o.kind,i.id,i.host,i.ip,i.title FROM outbox o JOIN incidents i ON i.id=o.incident WHERE o.delivered IS NULL AND o.cancelled IS NULL ORDER BY o.id LIMIT 1";
            using var r = c.ExecuteReader(); return r.Read() && r.GetInt64(3) <= now ? new(r.GetInt64(0), r.GetString(1), r.GetInt32(2), r.GetString(4), r.GetInt64(5), r.GetString(6), r.GetString(7), r.GetString(8)) : null;
        }
    }
    public void Delivery(long id, long now, long? messageId, string? error, int retrySeconds)
    {
        lock (_gate)
        {
            using var db = Open(); using var c = db.CreateCommand(); c.CommandText = "UPDATE outbox SET attempts=attempts+1,delivered=$del,message_id=$msg,last_error=$err,next_attempt=$next WHERE id=$id AND cancelled IS NULL";
            c.Parameters.AddWithValue("$del", error is null ? now : DBNull.Value); c.Parameters.AddWithValue("$msg", (object?)messageId ?? DBNull.Value); c.Parameters.AddWithValue("$err", (object?)error ?? DBNull.Value);
            c.Parameters.AddWithValue("$next", now + retrySeconds); c.Parameters.AddWithValue("$id", id); c.ExecuteNonQuery();
        }
    }
    public (DeliveryRow Row, string Lease)? Claim(long now)
    {
        lock (_gate)
        {
            var row = Next(now); if (row is null) return null;
            using var db = Open(); using var cmd = db.CreateCommand();
            string lease = Guid.NewGuid().ToString("N");
            cmd.CommandText = "UPDATE outbox SET lease=$lease,lease_until=$until WHERE id=$id AND delivered IS NULL AND cancelled IS NULL AND lease_until<=$now";
            cmd.Parameters.AddWithValue("$lease", lease); cmd.Parameters.AddWithValue("$until", now + 60); cmd.Parameters.AddWithValue("$id", row.Id); cmd.Parameters.AddWithValue("$now", now);
            return cmd.ExecuteNonQuery() == 1 ? (row, lease) : null;
        }
    }
    public bool Acknowledge(long id, string lease, long now, long? messageId, string? error, int retrySeconds)
    {
        lock (_gate)
        {
            using var db = Open(); using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE outbox SET attempts=attempts+1,delivered=$del,message_id=$msg,last_error=$err,next_attempt=$next,lease=NULL,lease_until=0 WHERE id=$id AND lease=$lease AND delivered IS NULL AND cancelled IS NULL";
            cmd.Parameters.AddWithValue("$del", error is null ? now : DBNull.Value); cmd.Parameters.AddWithValue("$msg", (object?)messageId ?? DBNull.Value); cmd.Parameters.AddWithValue("$err", (object?)error ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$next", now + Math.Clamp(retrySeconds, 5, 3600)); cmd.Parameters.AddWithValue("$id", id); cmd.Parameters.AddWithValue("$lease", lease);
            return cmd.ExecuteNonQuery() == 1;
        }
    }
    public long TelegramOffset(string botId, long? next = null)
    {
        lock (_gate)
        {
            using var db = Open(); using var cmd = db.CreateCommand();
            cmd.Parameters.AddWithValue("$key", "telegram-offset:" + botId);
            if (next is long offset)
            {
                cmd.CommandText = "INSERT INTO runtime(key,state) VALUES($key,$offset) ON CONFLICT(key) DO UPDATE SET state=CAST(max(CAST(state AS INTEGER),$offset) AS TEXT)";
                cmd.Parameters.AddWithValue("$offset", offset); cmd.ExecuteNonQuery();
            }
            cmd.CommandText = "SELECT state FROM runtime WHERE key=$key";
            return long.TryParse(cmd.ExecuteScalar()?.ToString(), out var current) ? current : 0;
        }
    }
    public object DeliveryStatus()
    {
        lock (_gate)
        {
            using var db = Open(); using var c = db.CreateCommand(); c.CommandText = "SELECT (SELECT count(*) FROM outbox WHERE delivered IS NULL AND cancelled IS NULL),(SELECT max(delivered) FROM outbox),(SELECT last_error FROM outbox WHERE cancelled IS NULL ORDER BY id DESC LIMIT 1)";
            using var r = c.ExecuteReader(); r.Read(); return new { pending = r.GetInt64(0), last_delivered = r.IsDBNull(1) ? (long?)null : r.GetInt64(1), error = r.IsDBNull(2) ? null : r.GetString(2) };
        }
    }
    public void Ports(long now, IReadOnlyList<RouterPort> ports)
    {
        lock (_gate)
        {
            using var db = Open(); using var tx = db.BeginTransaction();
            foreach (var p in ports)
            {
                using var c = db.CreateCommand(); c.Transaction = tx; c.CommandText = "INSERT OR REPLACE INTO port_history(time,port,rx,tx,link,speed) VALUES($t,$p,$r,$x,$l,$s)";
                c.Parameters.AddWithValue("$t", now); c.Parameters.AddWithValue("$p", p.Name); c.Parameters.AddWithValue("$r", (object?)p.RxBps ?? DBNull.Value); c.Parameters.AddWithValue("$x", (object?)p.TxBps ?? DBNull.Value); c.Parameters.AddWithValue("$l", p.Link ? 1 : 0); c.Parameters.AddWithValue("$s", p.SpeedBps); c.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }
    public object PortHistory(string port)
    {
        lock (_gate)
        {
            using var db = Open(); using var c = db.CreateCommand(); c.CommandText = "SELECT time,rx,tx FROM port_history WHERE port=$p AND time>$since ORDER BY time LIMIT 2000"; c.Parameters.AddWithValue("$p", port); c.Parameters.AddWithValue("$since", DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 7200);
            using var r = c.ExecuteReader(); var rows = new List<object>(); while (r.Read()) rows.Add(new { time = r.GetInt64(0), rx = r.IsDBNull(1) ? (double?)null : r.GetDouble(1), tx = r.IsDBNull(2) ? (double?)null : r.GetDouble(2) }); return rows;
        }
    }
    public void Purge(long now, int days)
    {
        lock (_gate)
        {
            using var db = Open(); using var c = db.CreateCommand(); c.CommandText = "DELETE FROM outbox WHERE (delivered IS NOT NULL OR cancelled IS NOT NULL) AND created<$old; DELETE FROM incidents WHERE resolved IS NOT NULL AND resolved<$old AND id NOT IN(SELECT incident FROM outbox); DELETE FROM port_history WHERE time<$ports;";
            c.Parameters.AddWithValue("$old", now - Math.Clamp(days, 30, 730) * 86400L); c.Parameters.AddWithValue("$ports", now - 7 * 86400L); c.ExecuteNonQuery();
        }
    }
}
