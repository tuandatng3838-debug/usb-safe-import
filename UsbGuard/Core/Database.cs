using System.Data;
using Microsoft.Data.Sqlite;

namespace UsbGuard.Core;

public class Database
{
    readonly string _cs;

    public Database()
    {
        Directory.CreateDirectory(AppPaths.Root);
        _cs = $"Data Source={Path.Combine(AppPaths.Root, "usbguard.db")}";
        Exec(@"CREATE TABLE IF NOT EXISTS devices(id INTEGER PRIMARY KEY AUTOINCREMENT, model TEXT, serial TEXT,
                 trusted INTEGER DEFAULT 0, first_seen TEXT, UNIQUE(model, serial));
               CREATE TABLE IF NOT EXISTS scans(id INTEGER PRIMARY KEY AUTOINCREMENT, device_id INTEGER, file_path TEXT,
                 sha256 TEXT, verdict TEXT, action TEXT, reason TEXT, time TEXT);
               CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY, value TEXT);");
    }

    void Exec(string sql, params (string, object?)[] ps)
    {
        using var c = new SqliteConnection(_cs);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (k, v) in ps) cmd.Parameters.AddWithValue(k, v ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    object? Scalar(string sql, params (string, object?)[] ps)
    {
        using var c = new SqliteConnection(_cs);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (k, v) in ps) cmd.Parameters.AddWithValue(k, v ?? DBNull.Value);
        var r = cmd.ExecuteScalar();
        return r is DBNull ? null : r;
    }

    public string? GetSetting(string key) =>
        Scalar("SELECT value FROM settings WHERE key=$k", ("$k", key)) as string;

    public void SetSetting(string key, string value) =>
        Exec("INSERT INTO settings(key,value) VALUES($k,$v) ON CONFLICT(key) DO UPDATE SET value=$v",
            ("$k", key), ("$v", value));

    internal (string? Mode, string? ApiKey) GetVirusTotalSettings()
    {
        using var connection = new SqliteConnection(_cs);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT (SELECT value FROM settings WHERE key='vt_enabled'), (SELECT value FROM settings WHERE key='vt_key')";
        using var row = command.ExecuteReader();
        return row.Read() ? (row.IsDBNull(0) ? null : row.GetString(0), row.IsDBNull(1) ? null : row.GetString(1)) : default;
    }

    internal void SetVirusTotalSettings(bool enabled, string apiKey) =>
        Exec("INSERT INTO settings(key,value) VALUES ('vt_enabled',$mode),('vt_key',$key) ON CONFLICT(key) DO UPDATE SET value=excluded.value",
            ("$mode", enabled ? "on" : "off"), ("$key", apiKey));

    public long UpsertDevice(string model, string serial)
    {
        Exec("INSERT OR IGNORE INTO devices(model,serial,first_seen) VALUES($m,$s,$t)",
            ("$m", model), ("$s", serial), ("$t", DateTime.Now.ToString("s")));
        return Convert.ToInt64(Scalar("SELECT id FROM devices WHERE model=$m AND serial=$s",
            ("$m", model), ("$s", serial)));
    }

    public bool IsTrusted(long id) =>
        Convert.ToInt32(Scalar("SELECT trusted FROM devices WHERE id=$i", ("$i", id)) ?? 0) == 1;

    public void SetTrusted(long id, bool trusted) =>
        Exec("UPDATE devices SET trusted=$t WHERE id=$i", ("$t", trusted ? 1 : 0), ("$i", id));

    public void AddScan(long deviceId, ScanResult r, string action) =>
        Exec(@"INSERT INTO scans(device_id,file_path,sha256,verdict,action,reason,time)
               VALUES($d,$p,$h,$v,$a,$r,$t)",
            ("$d", deviceId), ("$p", r.Path), ("$h", r.Sha256), ("$v", r.Verdict.ToString()),
            ("$a", action), ("$r", r.Reason), ("$t", DateTime.Now.ToString("s")));

    public DataTable GetScans()
    {
        using var c = new SqliteConnection(_cs);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"SELECT s.time AS Time, d.model AS Device, s.file_path AS File, s.verdict AS Verdict,
                                   s.action AS Action, s.reason AS Reason, s.sha256 AS SHA256
                            FROM scans s LEFT JOIN devices d ON d.id=s.device_id ORDER BY s.id DESC LIMIT 1000";
        var dt = new DataTable();
        using var rd = cmd.ExecuteReader();
        dt.Load(rd);
        return dt;
    }
}
