using System.Globalization;
using Microsoft.Data.Sqlite;

internal enum EventWriteResult
{
    Stored,
    Retry,
    Conflict
}

internal sealed record StoredMachine(string Machine, bool EnrollmentConsumed, bool Revoked,
    byte[]? CredentialDigest, DateTime? LastContactUtc, string? PolicyState, int? PolicyVersion);

internal sealed class LabStore : IDisposable
{
    // Keep the synthetic identities and the observation-only schema in separate databases.
    private const int DemoSchema = 1;
    private const int MonitorSchema = 2;
    private const int MigratedMonitorSchema = 3;
    private static readonly (string Name, string Type, int Key)[] MachineColumns =
    [
        ("machine", "TEXT", 1), ("enrollment_consumed", "INTEGER", 0), ("revoked", "INTEGER", 0),
        ("credential_digest", "BLOB", 0), ("last_contact_utc", "TEXT", 0),
        ("policy_state", "TEXT", 0), ("policy_version", "INTEGER", 0)
    ];
    private static readonly (string Name, string Type, int Key)[] EventColumns =
    [
        ("machine", "TEXT", 1), ("event_id", "INTEGER", 2), ("usb", "TEXT", 0),
        ("session_no", "INTEGER", 0), ("occurred_utc", "TEXT", 0), ("kind", "TEXT", 0),
        ("decision", "TEXT", 0), ("audit", "TEXT", 0), ("policy_version", "INTEGER", 0)
    ];
    private static readonly (string Name, string Type, int Key)[] EnrollmentWindowColumns =
    [
        ("machine", "TEXT", 1), ("token_digest", "BLOB", 0), ("issued_utc", "TEXT", 0),
        ("expires_utc", "TEXT", 0)
    ];
    private readonly SqliteConnection connection;

    private LabStore(SqliteConnection connection) => this.connection = connection;

    internal static LabStore Create(string databasePath, bool monitor = false)
    {
        string path = Path.GetFullPath(databasePath);
        if (File.Exists(path) || Directory.Exists(path))
            throw new InvalidOperationException("Lab database already exists; open it instead.");
        string? directory = Path.GetDirectoryName(path);
        if (directory is null)
            throw new ArgumentException("Lab database must be a file path.", nameof(databasePath));

        SqliteConnection? connection = null;
        try
        {
            Directory.CreateDirectory(directory);
            connection = OpenConnection(path, SqliteOpenMode.ReadWriteCreate);
            using var transaction = connection.BeginTransaction();
            using (var schema = connection.CreateCommand())
            {
                schema.Transaction = transaction;
                schema.CommandText = $"""
                    CREATE TABLE machines (
                        machine TEXT NOT NULL PRIMARY KEY CHECK (machine IN ('A', 'B')),
                        enrollment_consumed INTEGER NOT NULL CHECK (enrollment_consumed IN (0, 1)),
                        revoked INTEGER NOT NULL CHECK (revoked IN (0, 1)),
                        credential_digest BLOB CHECK (
                            credential_digest IS NULL OR
                            (typeof(credential_digest) = 'blob' AND length(credential_digest) = 32)),
                        last_contact_utc TEXT,
                        policy_state TEXT,
                        policy_version INTEGER,
                        CHECK (
                            (last_contact_utc IS NULL AND policy_state IS NULL AND policy_version IS NULL) OR
                            (last_contact_utc IS NOT NULL AND policy_state IN ({(monitor ? "'monitor'" : "'applied', 'pending'")}) AND
                             policy_version IN (1, 2))),
                        CHECK (
                            (enrollment_consumed = 0 AND revoked = 0 AND credential_digest IS NULL) OR
                            (enrollment_consumed = 1 AND revoked = 0 AND credential_digest IS NOT NULL) OR
                            (enrollment_consumed = 1 AND revoked = 1 AND credential_digest IS NULL))
                    ) STRICT;
                    CREATE TABLE events (
                        machine TEXT NOT NULL CHECK (machine IN ('A', 'B')),
                        event_id INTEGER NOT NULL CHECK (event_id > 0),
                        usb TEXT NOT NULL CHECK (usb IN ('A', 'B')),
                        session_no INTEGER NOT NULL CHECK (session_no > 0),
                        occurred_utc TEXT NOT NULL CHECK (length(occurred_utc) = 20),
                        kind TEXT NOT NULL CHECK (kind IN ('attach', 'detach')),
                        decision TEXT NOT NULL,
                        audit TEXT NOT NULL CHECK (audit IN ('ok', 'failed')),
                        policy_version INTEGER NOT NULL CHECK (policy_version IN (1, 2)),
                        PRIMARY KEY (machine, event_id),
                        FOREIGN KEY (machine) REFERENCES machines (machine),
                        CHECK (
                            (kind = 'attach' AND decision IN ({(monitor ? "'observe'" : "'allow', 'deny'")})) OR
                            (kind = 'detach' AND decision = 'none'))
                    ) STRICT;
                    INSERT INTO machines (machine, enrollment_consumed, revoked, credential_digest)
                        VALUES ('A', 0, 0, NULL), ('B', 0, 0, NULL);
                    PRAGMA user_version = {(monitor ? MonitorSchema : DemoSchema)};
                    """;
                schema.ExecuteNonQuery();
            }
            transaction.Commit();
            var store = new LabStore(connection);
            store.ValidateSchema(monitor);
            return store;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException or
                                       InvalidOperationException or FormatException or OverflowException)
        {
            connection?.Dispose();
            throw new InvalidOperationException("Could not create the lab database.", ex);
        }
    }

    internal static LabStore Open(string databasePath, bool monitor = false)
    {
        string path = Path.GetFullPath(databasePath);
        if (!File.Exists(path))
            throw new InvalidOperationException("Lab database does not exist.");
        if (new FileInfo(path).Length == 0)
            throw new InvalidOperationException("Lab database is empty.");

        SqliteConnection? connection = null;
        try
        {
            connection = OpenConnection(path, SqliteOpenMode.ReadWrite);
            var store = new LabStore(connection);
            store.ValidateSchema(monitor);
            return store;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException or
                                       InvalidOperationException or FormatException or OverflowException)
        {
            connection?.Dispose();
            throw new InvalidOperationException("Lab database is corrupt or incompatible.", ex);
        }
    }

    internal static LabStore MigrateMonitorCopy(LabStore source, string destinationPath)
    {
        string destination = Path.GetFullPath(destinationPath);
        if (File.Exists(destination) || Directory.Exists(destination))
            throw new InvalidOperationException("Migration destination already exists.");
        string sourcePath = Path.GetFullPath(source.connection.DataSource);
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (string.Equals(sourcePath, destination, comparison))
            throw new InvalidOperationException("Migration destination must differ from the source.");
        source.ValidateMonitorMigrationSource();
        // Reserve the destination atomically so a concurrent writer cannot be overwritten.
        using (File.Open(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }

        SqliteConnection? created = null;
        try
        {
            created = OpenConnection(destination, SqliteOpenMode.ReadWrite);
            source.connection.BackupDatabase(created);
            var store = new LabStore(created);
            store.UpgradeMonitorCopy();
            created = null;
            return store;
        }
        catch
        {
            created?.Dispose();
            throw;
        }
    }

    private void UpgradeMonitorCopy()
    {
        int version = ReadVersion();
        if (version == MigratedMonitorSchema)
        {
            ValidateMigratedSchema(null);
            return;
        }
        if (version != MonitorSchema)
            throw new InvalidOperationException("Only Q4 monitor version 2 can be migrated.");
        ValidateSchema(monitor: true);
        ReadMachines();

        using (var transaction = connection.BeginTransaction())
        {
            using (var ddl = connection.CreateCommand())
            {
                ddl.Transaction = transaction;
                ddl.CommandText = """
                    CREATE TABLE enrollment_windows (
                        machine TEXT NOT NULL PRIMARY KEY CHECK (machine IN ('A', 'B')),
                        token_digest BLOB NOT NULL CHECK (typeof(token_digest) = 'blob' AND length(token_digest) = 32),
                        issued_utc TEXT NOT NULL CHECK (length(issued_utc) = 20),
                        expires_utc TEXT NOT NULL CHECK (length(expires_utc) = 20),
                        CHECK (expires_utc >= issued_utc),
                        FOREIGN KEY (machine) REFERENCES machines (machine)
                    ) STRICT;
                    PRAGMA user_version = 3;
                    """;
                ddl.ExecuteNonQuery();
            }
            ValidateMigratedSchema(transaction);
            transaction.Commit();
        }
        ValidateMigratedSchema(null);
    }

    internal LabStore ValidateMigratedFixture()
    {
        ValidateMigratedSchema(null);
        return this;
    }

    internal StoredMachine[] ReadMachines() => ReadMachines(null);

    private StoredMachine[] ReadMachines(SqliteTransaction? transaction)
    {
        try
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT machine, enrollment_consumed, revoked, credential_digest,
                       last_contact_utc, policy_state, policy_version
                FROM machines ORDER BY machine;
                """;
            using var reader = command.ExecuteReader();
            var machines = new List<StoredMachine>();
            while (reader.Read())
            {
                string machine = reader.GetString(0);
                bool consumed = ReadFlag(reader.GetInt32(1));
                bool revoked = ReadFlag(reader.GetInt32(2));
                byte[]? digest = reader.IsDBNull(3) ? null : reader.GetFieldValue<byte[]>(3);
                DateTime? contact = reader.IsDBNull(4) ? null : ParseUtc(reader.GetString(4));
                string? state = reader.IsDBNull(5) ? null : reader.GetString(5);
                int? version = reader.IsDBNull(6) ? null : reader.GetInt32(6);
                bool credentialValid = !consumed
                    ? !revoked && digest is null
                    : revoked ? digest is null : digest is { Length: 32 };
                bool policyValid = contact is null
                    ? state is null && version is null
                    : (state is "applied" or "pending" or "monitor") && (version is 1 or 2);
                if (machine is not ("A" or "B") || !credentialValid || !policyValid)
                    throw new InvalidOperationException();
                machines.Add(new(machine, consumed, revoked, digest, contact, state, version));
            }
            if (machines.Count != 2 || machines[0].Machine != "A" || machines[1].Machine != "B")
                throw new InvalidOperationException();
            return machines.ToArray();
        }
        catch (Exception ex) when (ex is SqliteException or InvalidOperationException or InvalidCastException or
                                       FormatException or OverflowException)
        {
            throw new InvalidOperationException("Lab database contains invalid machine state.", ex);
        }
    }

    internal UsbEvent[] ReadEvents() => ReadEvents(null);

    private UsbEvent[] ReadEvents(SqliteTransaction? transaction)
    {
        try
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT machine, event_id, usb, session_no, occurred_utc,
                       kind, decision, audit, policy_version
                FROM events ORDER BY occurred_utc, event_id;
                """;
            using var reader = command.ExecuteReader();
            var events = new List<UsbEvent>();
            while (reader.Read())
            {
                string machine = reader.GetString(0);
                if (machine is not ("A" or "B"))
                    throw new InvalidOperationException();
                var fields = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["machine"] = machine,
                    ["eventId"] = reader.GetInt32(1),
                    ["usb"] = reader.GetString(2),
                    ["session"] = reader.GetInt32(3),
                    ["occurredUtc"] = reader.GetString(4),
                    ["kind"] = reader.GetString(5),
                    ["decision"] = reader.GetString(6),
                    ["audit"] = reader.GetString(7),
                    ["policyVersion"] = reader.GetInt32(8)
                };
                var report = UsbEvent.Parse(fields, machine, DateTime.MaxValue);
                if (report is null)
                    throw new InvalidOperationException();
                events.Add(report);
            }
            return events.ToArray();
        }
        catch (Exception ex) when (ex is SqliteException or InvalidOperationException or InvalidCastException or
                                       FormatException or OverflowException)
        {
            throw new InvalidOperationException("Lab database contains invalid event state.", ex);
        }
    }

    internal void ConsumeEnrollment(string machine, byte[] digest)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE machines
            SET enrollment_consumed = 1, credential_digest = $digest
            WHERE machine = $machine AND enrollment_consumed = 0 AND revoked = 0;
            """;
        command.Parameters.AddWithValue("$machine", machine);
        command.Parameters.Add("$digest", SqliteType.Blob).Value = digest;
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Enrollment state could not be persisted.");
    }

    internal void RecordHeartbeat(string machine, DateTime utcNow, string state, int version)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE machines
            SET last_contact_utc = $contact, policy_state = $state, policy_version = $version
            WHERE machine = $machine AND enrollment_consumed = 1 AND revoked = 0;
            """;
        command.Parameters.AddWithValue("$machine", machine);
        command.Parameters.AddWithValue("$contact", utcNow.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$state", state);
        command.Parameters.AddWithValue("$version", version);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Heartbeat state could not be persisted.");
    }

    internal void Revoke(string machine)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE machines
            SET revoked = 1, credential_digest = NULL
            WHERE machine = $machine AND enrollment_consumed = 1;
            """;
        command.Parameters.AddWithValue("$machine", machine);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Revocation could not be persisted.");
    }

    internal EventWriteResult StoreEvent(UsbEvent report)
    {
        using var transaction = connection.BeginTransaction();
        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO events
                    (machine, event_id, usb, session_no, occurred_utc,
                     kind, decision, audit, policy_version)
                VALUES
                    ($machine, $eventId, $usb, $session, $occurredUtc,
                     $kind, $decision, $audit, $policyVersion)
                ON CONFLICT (machine, event_id) DO NOTHING;
                """;
            insert.Parameters.AddWithValue("$machine", report.Machine);
            insert.Parameters.AddWithValue("$eventId", report.EventId);
            insert.Parameters.AddWithValue("$usb", report.Usb);
            insert.Parameters.AddWithValue("$session", report.Session);
            insert.Parameters.AddWithValue("$occurredUtc",
                report.OccurredUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            insert.Parameters.AddWithValue("$kind", report.Kind);
            insert.Parameters.AddWithValue("$decision", report.Decision);
            insert.Parameters.AddWithValue("$audit", report.Audit);
            insert.Parameters.AddWithValue("$policyVersion", report.PolicyVersion);
            if (insert.ExecuteNonQuery() == 1)
            {
                transaction.Commit();
                return EventWriteResult.Stored;
            }
        }

        UsbEvent existing = ReadEvent(report.Machine, report.EventId, transaction) ??
            throw new InvalidOperationException("The conflicting event could not be read.");
        transaction.Commit();
        return existing == report ? EventWriteResult.Retry : EventWriteResult.Conflict;
    }

    public void Dispose() => connection.Dispose();

    private void ValidateSchema(bool monitor)
    {
        ValidateVersion(monitor ? MonitorSchema : DemoSchema, null);
        ValidateColumns(null, "machines", MachineColumns);
        ValidateColumns(null, "events", EventColumns);
        CheckIntegrity(null);
    }

    private void ValidateMonitorMigrationSource()
    {
        ValidateSchema(monitor: true);
        ReadMachines();
    }

    private void ValidateMigratedSchema(SqliteTransaction? transaction)
    {
        ValidateVersion(MigratedMonitorSchema, transaction);
        ValidateColumns(transaction, "machines", MachineColumns);
        ValidateColumns(transaction, "events", EventColumns);
        ValidateColumns(transaction, "enrollment_windows", EnrollmentWindowColumns);
        foreach (var machine in ReadMachines(transaction))
        {
            if (machine.LastContactUtc is not null &&
                (machine.PolicyState != "monitor" || machine.PolicyVersion != 1))
                throw new InvalidOperationException("Migrated fixture has non-monitor policy state.");
        }
        var events = ReadEvents(transaction);
        foreach (var report in events)
        {
            if (report.Usb != report.Machine || report.PolicyVersion != 1 ||
                (report.Kind == "attach" ? report.Decision != "observe" : report.Decision != "none"))
                throw new InvalidOperationException("Migrated fixture is not observation-only.");
        }
        using (var count = connection.CreateCommand())
        {
            count.Transaction = transaction;
            count.CommandText = "SELECT count(*) FROM enrollment_windows;";
            if ((long)count.ExecuteScalar()! != 0)
                throw new InvalidOperationException("Migrated enrollment windows must be empty.");
        }
        CheckIntegrity(transaction);
    }

    private int ReadVersion(SqliteTransaction? transaction = null)
    {
        using var version = connection.CreateCommand();
        version.Transaction = transaction;
        version.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private void ValidateVersion(int expected, SqliteTransaction? transaction)
    {
        if (ReadVersion(transaction) != expected)
            throw new InvalidOperationException("Unsupported lab database version.");
    }

    private void CheckIntegrity(SqliteTransaction? transaction)
    {
        using var check = connection.CreateCommand();
        check.Transaction = transaction;
        check.CommandText = "PRAGMA integrity_check;";
        using var reader = check.ExecuteReader();
        if (!reader.Read() || reader.GetString(0) != "ok" || reader.Read())
            throw new InvalidOperationException("Lab database integrity check failed.");
    }

    private void ValidateColumns(SqliteTransaction? transaction, string table,
        (string Name, string Type, int Key)[] expected)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"PRAGMA table_info({table});";
        using var reader = command.ExecuteReader();
        int index = 0;
        while (reader.Read())
        {
            if (index >= expected.Length || reader.GetString(1) != expected[index].Name ||
                reader.GetString(2) != expected[index].Type || reader.GetInt32(5) != expected[index].Key)
                throw new InvalidOperationException("Lab database schema is incompatible.");
            index++;
        }
        if (index != expected.Length)
            throw new InvalidOperationException("Lab database schema is incompatible.");
    }

    private UsbEvent? ReadEvent(string machine, int eventId, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT machine, event_id, usb, session_no, occurred_utc,
                   kind, decision, audit, policy_version
            FROM events WHERE machine = $machine AND event_id = $eventId;
            """;
        command.Parameters.AddWithValue("$machine", machine);
        command.Parameters.AddWithValue("$eventId", eventId);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
            return null;
        string storedMachine = reader.GetString(0);
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["machine"] = storedMachine,
            ["eventId"] = reader.GetInt32(1),
            ["usb"] = reader.GetString(2),
            ["session"] = reader.GetInt32(3),
            ["occurredUtc"] = reader.GetString(4),
            ["kind"] = reader.GetString(5),
            ["decision"] = reader.GetString(6),
            ["audit"] = reader.GetString(7),
            ["policyVersion"] = reader.GetInt32(8)
        };
        var report = UsbEvent.Parse(fields, storedMachine, DateTime.MaxValue);
        if (report is null)
            throw new InvalidOperationException("The stored event is invalid.");
        return report;
    }

    private static SqliteConnection OpenConnection(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false,
            ForeignKeys = true
        }.ToString());
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA synchronous = FULL;";
            command.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static bool ReadFlag(int value) => value is 0 or 1
        ? value == 1
        : throw new InvalidOperationException();

    private static DateTime ParseUtc(string value)
    {
        if (DateTime.TryParseExact(value, "O", CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out DateTime result) &&
            result.Kind == DateTimeKind.Utc &&
            result.ToString("O", CultureInfo.InvariantCulture) == value)
            return result;
        throw new InvalidOperationException();
    }
}
