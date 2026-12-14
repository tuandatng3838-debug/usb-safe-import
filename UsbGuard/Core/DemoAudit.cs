using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace UsbGuard.Core;

internal sealed record DemoAuditCheck(bool Valid, long Events, string? Issue = null, long? Sequence = null);

internal static class DemoAudit
{
    const int Version = 1;
    static readonly byte[] Genesis = new byte[32];
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    readonly record struct SourceKey(string Entity, string Id);
    sealed record Source(SourceKey Key, byte[] Data);

    public static string UtcNow() => DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

    public static void Initialize(SqliteConnection db)
    {
        using var txn = db.BeginTransaction(deferred: false);
        using var create = Command(db, txn, """
            CREATE TABLE IF NOT EXISTS demo_audit_meta (
                singleton INTEGER PRIMARY KEY CHECK(singleton = 1), version INTEGER NOT NULL, started TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS demo_audit (
                seq INTEGER PRIMARY KEY, version INTEGER NOT NULL, operation TEXT NOT NULL,
                entity TEXT NOT NULL, source_key TEXT NOT NULL, recorded_at TEXT NOT NULL,
                data BLOB NOT NULL, prior BLOB NOT NULL, digest BLOB NOT NULL);
            """);
        create.ExecuteNonQuery();
        using var exists = Command(db, txn, "SELECT version FROM demo_audit_meta WHERE singleton=1");
        if (exists.ExecuteScalar() is null)
        {
            string started = UtcNow();
            using var meta = Command(db, txn, "INSERT INTO demo_audit_meta VALUES (1,$version,$started)",
                ("$version", Version), ("$started", started));
            meta.ExecuteNonQuery();
            Append(db, txn, "initialized", new(new("meta", "demo"), EncodeFields()), started);

            // Existing records are observations made at migration. Their original timestamps remain in the snapshots.
            foreach (var source in ReadSources(db, txn))
                Append(db, txn, "legacy-observed", source, started);
        }
        txn.Commit();
    }

    public static void RecordRun(SqliteConnection db, SqliteTransaction txn, string id, string time, string? version,
        string? source, string? attachment, string? decision) =>
        Append(db, txn, "recorded", new(new("run", id), EncodeRun(time, version, source, attachment, decision)), UtcNow());

    // Preserve the original encoding for runs written before source metadata was stored.
    static byte[] EncodeRun(string time, string? version, string? source, string? attachment, string? decision)
    {
        if (source is not null || attachment is not null || decision is not null)
            return EncodeFields(time, version, source, attachment, decision);
        return version is null ? EncodeFields(time) : EncodeFields(time, version);
    }

    public static void RecordDecision(SqliteConnection db, SqliteTransaction txn, string runId, int fixtureKey, DemoResult item)
    {
        string id = runId + ":" + fixtureKey.ToString(CultureInfo.InvariantCulture);
        Append(db, txn, "recorded", new(new("decision", id), EncodeDecision(item.InputHash, item.OutputHash, item.Reason, item.InputName)), UtcNow());
    }

    static byte[] EncodeDecision(string? input, string? output, string reason, string? name) =>
        name is null ? EncodeFields(input, output, reason) : EncodeFields(input, output, reason, name);

    public static void RecordView(SqliteConnection db, SqliteTransaction txn, string id, string operation)
    {
        using var cmd = Command(db, txn, """
            SELECT run_id,time,CAST(file_count AS TEXT),status,requested FROM demo_view WHERE id=$id
            """, ("$id", id));
        byte[] data;
        using (var row = cmd.ExecuteReader())
        {
            if (!row.Read()) throw new InvalidDataException("Missing Sandbox view for audit.");
            data = EncodeFields(row.GetString(0), row.GetString(1), row.GetString(2), row.GetString(3), ReadNullable(row, 4));
        }
        Append(db, txn, operation, new(new("view", id), data), UtcNow());
    }

    static void Append(SqliteConnection db, SqliteTransaction txn, string operation, Source source, string recorded)
    {
        long sequence = 1;
        byte[] previous = Genesis;
        using (var tail = Command(db, txn, "SELECT seq,digest FROM demo_audit ORDER BY seq DESC LIMIT 1"))
        using (var row = tail.ExecuteReader())
        {
            if (row.Read())
            {
                sequence = checked(row.GetInt64(0) + 1);
                previous = row.GetFieldValue<byte[]>(1);
            }
        }
        if ((sequence == 1) != (operation == "initialized") || previous.Length != SHA256.HashSizeInBytes)
            throw new InvalidDataException("Invalid audit chain tail.");
        byte[] digest = Digest(sequence, operation, source.Key, recorded, source.Data, previous);
        using var append = Command(db, txn, """
            INSERT INTO demo_audit(seq,version,operation,entity,source_key,recorded_at,data,prior,digest)
            VALUES ($seq,$version,$operation,$entity,$key,$recorded,$data,$prior,$digest)
            """, ("$seq", sequence), ("$version", Version), ("$operation", operation), ("$entity", source.Key.Entity),
            ("$key", source.Key.Id), ("$recorded", recorded), ("$data", source.Data), ("$prior", previous), ("$digest", digest));
        append.ExecuteNonQuery();
    }

    // Verification opens an independent read-only connection and compares both tables from one SQLite snapshot.
    public static DemoAuditCheck Verify(string databasePath)
    {
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = databasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false
            }.ToString());
            db.Open();
            using var txn = db.BeginTransaction(deferred: true);
            return VerifySnapshot(db, txn);
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return new(false, 0, "unavailable");
        }
        catch (Exception ex) when (ex is InvalidCastException or InvalidOperationException or FormatException or
            OverflowException or EncoderFallbackException)
        {
            return new(false, 0, "invalid-record");
        }
    }

    internal static DemoAuditCheck VerifySnapshot(SqliteConnection db, SqliteTransaction txn)
    {
        string started;
        using (var meta = Command(db, txn, "SELECT version,started FROM demo_audit_meta WHERE singleton=1"))
        using (var row = meta.ExecuteReader())
        {
            if (!row.Read() || row.GetInt32(0) != Version) return new(false, 0, "missing-baseline");
            started = row.GetString(1);
        }

        var latest = new Dictionary<SourceKey, (long Sequence, byte[] Data)>();
        long count = 0;
        byte[] previous = Genesis;
        using (var events = Command(db, txn, """
            SELECT seq,version,operation,entity,source_key,recorded_at,data,prior,digest FROM demo_audit ORDER BY seq
            """))
        using (var row = events.ExecuteReader())
        while (row.Read())
        {
            long sequence = row.GetInt64(0);
            string operation = row.GetString(2);
            var key = new SourceKey(row.GetString(3), row.GetString(4));
            string recorded = row.GetString(5);
            byte[] data = row.GetFieldValue<byte[]>(6);
            byte[] prior = row.GetFieldValue<byte[]>(7);
            byte[] digest = row.GetFieldValue<byte[]>(8);
            if (sequence != count + 1 || row.GetInt32(1) != Version ||
                !prior.AsSpan().SequenceEqual(previous) ||
                !digest.AsSpan().SequenceEqual(Digest(sequence, operation, key, recorded, data, prior)))
                return new(false, count, "chain-mismatch", count + 1);

            if (sequence == 1)
            {
                if (operation != "initialized" || key != new SourceKey("meta", "demo") ||
                    recorded != started || !data.AsSpan().SequenceEqual(EncodeFields()))
                    return new(false, count, "missing-baseline", 1);
            }
            else
            {
                if (!CanRecord(key.Entity, operation) ||
                    (latest.ContainsKey(key) && (key.Entity != "view" || operation is "prepared" or "legacy-observed")))
                    return new(false, count, "invalid-record", sequence);
                latest[key] = (sequence, data);
            }
            previous = digest;
            count = sequence;
        }
        if (count == 0) return new(false, 0, "missing-baseline", 1);

        foreach (var source in ReadSources(db, txn))
        {
            if (!latest.Remove(source.Key, out var audited)) return new(false, count, "unaudited-source");
            if (!source.Data.AsSpan().SequenceEqual(audited.Data))
                return new(false, count, "source-mismatch", audited.Sequence);
        }
        if (latest.Count > 0) return new(false, count, "missing-source", latest.Values.Min(audit => audit.Sequence));
        return new(true, count);
    }

    static bool CanRecord(string entity, string operation) => entity switch
    {
        "run" or "decision" => operation is "recorded" or "legacy-observed",
        "view" => operation is "legacy-observed" or "prepared" or "launch-requested" or "launch-failed" or "closed",
        _ => false
    };

    static List<Source> ReadSources(SqliteConnection db, SqliteTransaction txn)
    {
        using var cmd = Command(db, txn, """
            SELECT 'run',id,time,app_version,source,attachment,device_decision FROM demo_run
            UNION ALL
            SELECT 'decision',run_id || ':' || CAST(fixture AS TEXT),input_hash,output_hash,reason,input_name,NULL FROM demo_result
            UNION ALL
            SELECT 'view',id,run_id,time,CAST(file_count AS TEXT),status,requested FROM demo_view
            """);
        using var rows = cmd.ExecuteReader();
        var sources = new List<Source>();
        while (rows.Read())
        {
            var key = new SourceKey(rows.GetString(0), rows.GetString(1));
            byte[] data = key.Entity switch
            {
                "run" => EncodeRun(rows.GetString(2), ReadNullable(rows, 3), ReadNullable(rows, 4),
                    ReadNullable(rows, 5), ReadNullable(rows, 6)),
                "decision" => EncodeDecision(ReadNullable(rows, 2), ReadNullable(rows, 3), rows.GetString(4), ReadNullable(rows, 5)),
                _ => EncodeFields(rows.GetString(2), rows.GetString(3), rows.GetString(4), rows.GetString(5), ReadNullable(rows, 6))
            };
            sources.Add(new(key, data));
        }
        return sources;
    }

    static string? ReadNullable(SqliteDataReader row, int index) => row.IsDBNull(index) ? null : row.GetString(index);

    static byte[] Digest(long sequence, string operation, SourceKey key, string recorded, byte[] data, byte[] previous)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Utf8, leaveOpen: true);
        WriteField(writer, "UsbGuard.demo.audit");
        writer.Write(Version);
        writer.Write(sequence);
        writer.Write(previous);
        WriteField(writer, operation);
        WriteField(writer, key.Entity);
        WriteField(writer, key.Id);
        WriteField(writer, recorded);
        writer.Write(data.Length);
        writer.Write(data);
        return SHA256.HashData(stream.GetBuffer().AsSpan(0, checked((int)stream.Length)));
    }

    // V1 uses little-endian integers, strict UTF-8, and a signed byte count (-1 is null).
    internal static byte[] EncodeFields(params string?[] values)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Utf8, leaveOpen: true);
        writer.Write(values.Length);
        foreach (string? value in values) WriteField(writer, value);
        return stream.ToArray();
    }

    static void WriteField(BinaryWriter writer, string? value)
    {
        if (value is null) { writer.Write(-1); return; }
        byte[] bytes = Utf8.GetBytes(value);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    static SqliteCommand Command(SqliteConnection db, SqliteTransaction txn, string sql, params (string Name, object Value)[] parameters)
    {
        var cmd = db.CreateCommand();
        cmd.Transaction = txn;
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value);
        return cmd;
    }
}
