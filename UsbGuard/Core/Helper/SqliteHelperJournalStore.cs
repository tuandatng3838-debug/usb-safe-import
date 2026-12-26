using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Data.Sqlite;

namespace UsbGuard.Core.Helper;

// The caller owns the directory for this simulated journal. Keep the lease until
// the dispatcher is done, including across the backend calls between saves.
internal sealed class SqliteHelperJournalStore : IHelperJournalStore, IDisposable
{
    const long SchemaVersion = 1;
    const string Schema = """
        CREATE TABLE helper_journal (
            transaction_id TEXT PRIMARY KEY NOT NULL,
            payload TEXT NOT NULL,
            checksum TEXT NOT NULL
        ) STRICT
        """;

    static readonly JsonSerializerOptions Serialization = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers = { type =>
            {
                foreach (var property in type.Properties) property.IsRequired = true;
            } }
        }
    };

    readonly SqliteConnection db;
    readonly FileStream writer;

    public SqliteHelperJournalStore(string databasePath)
    {
        string path = Path.GetFullPath(databasePath);
        db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false
        }.ToString());
        // Leave the lease file in place so contenders always lock the same file.
        writer = new FileStream(path + ".writer", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            bool existing = File.Exists(path);
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "PRAGMA synchronous = FULL";
            command.ExecuteNonQuery();

            if (!existing)
            {
                using var transaction = db.BeginTransaction();
                command.Transaction = transaction;
                command.CommandText = $"{Schema}; PRAGMA user_version = {SchemaVersion}";
                command.ExecuteNonQuery();
                transaction.Commit();
                command.Transaction = null;
            }

            command.CommandText = "PRAGMA user_version";
            if (!Equals(command.ExecuteScalar(), SchemaVersion))
                throw new IOException("Unsupported helper journal schema version.");
            command.CommandText = "SELECT sql FROM sqlite_schema WHERE type = 'table' AND name = 'helper_journal'";
            if (!Equals(command.ExecuteScalar(), Schema))
                throw new IOException("Invalid helper journal schema.");
        }
        catch (SqliteException error)
        {
            Dispose();
            throw new IOException("The helper journal could not be opened.", error);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public HelperJournalEntry? Load(Guid transactionId)
    {
        lock (this)
        {
            try
            {
                using var command = db.CreateCommand();
                command.CommandText = "SELECT payload, checksum FROM helper_journal WHERE transaction_id = $id";
                command.Parameters.AddWithValue("$id", transactionId.ToString("D"));
                using var row = command.ExecuteReader();
                if (!row.Read()) return null;
                string payload = row.GetString(0);
                if (!string.Equals(row.GetString(1), Checksum(payload), StringComparison.Ordinal))
                    throw new IOException("The helper journal checksum does not match.");

                var entry = JsonSerializer.Deserialize<HelperJournalEntry>(payload, Serialization);
                Validate(entry, transactionId);
                return entry;
            }
            catch (SqliteException error)
            {
                throw new IOException("The helper journal could not be read.", error);
            }
            catch (JsonException error)
            {
                throw new IOException("The helper journal data is invalid.", error);
            }
        }
    }

    public IReadOnlyList<HelperJournalEntry> ListEntries()
    {
        lock (this)
        {
            try
            {
                using var command = db.CreateCommand();
                command.CommandText = "SELECT transaction_id FROM helper_journal ORDER BY rowid DESC";
                var ids = new List<Guid>();
                using (var rows = command.ExecuteReader())
                    while (rows.Read())
                    {
                        if (!Guid.TryParseExact(rows.GetString(0), "D", out Guid id) || id == Guid.Empty)
                            throw new IOException("Invalid helper journal transaction ID.");
                        ids.Add(id);
                    }
                return ids.Select(id => Load(id) ?? throw new IOException("Missing helper journal entry.")).ToArray();
            }
            catch (SqliteException error)
            {
                throw new IOException("The helper journal could not be listed.", error);
            }
        }
    }

    public void Save(HelperJournalEntry entry)
    {
        Validate(entry, entry.Id);
        lock (this)
        {
            try
            {
                using var transaction = db.BeginTransaction();
                using var command = db.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    INSERT INTO helper_journal (transaction_id, payload, checksum) VALUES ($id, $payload, $checksum)
                    ON CONFLICT(transaction_id) DO UPDATE SET payload = excluded.payload, checksum = excluded.checksum
                    """;
                command.Parameters.AddWithValue("$id", entry.Id.ToString("D"));
                string payload = JsonSerializer.Serialize(entry, Serialization);
                command.Parameters.AddWithValue("$payload", payload);
                command.Parameters.AddWithValue("$checksum", Checksum(payload));
                command.ExecuteNonQuery();
                transaction.Commit();
            }
            catch (SqliteException error)
            {
                throw new IOException("The helper journal could not be saved.", error);
            }
        }
    }

    public void Dispose()
    {
        lock (this)
        {
            try { db.Dispose(); }
            finally { writer.Dispose(); }
        }
    }

    static string Checksum(string payload) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));

    static void Validate(HelperJournalEntry? entry, Guid transactionId)
    {
        if (entry is null || entry.Id != transactionId || entry.Id == Guid.Empty ||
            string.IsNullOrWhiteSpace(entry.Target) || string.IsNullOrWhiteSpace(entry.BaselineVersion) ||
            entry.Steps.IsDefaultOrEmpty)
            throw new IOException("Invalid helper journal entry.");

        var settings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var receipts = new HashSet<Guid>();
        foreach (var step in entry.Steps)
        {
            if (step?.Address is null || step.Before is null ||
                !string.Equals(step.Address.Target, entry.Target, StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(step.Address.Setting) || !settings.Add(step.Address.Setting) ||
                step.ApplyReceipt == Guid.Empty || step.RestoreReceipt == Guid.Empty ||
                !receipts.Add(step.ApplyReceipt) || !receipts.Add(step.RestoreReceipt) ||
                !Enum.IsDefined(step.Progress) ||
                (step.Progress == HelperStepProgress.Unchanged) != (step.Before.Value == step.Desired))
                throw new IOException("Invalid helper journal step.");

            bool needsAppliedState = step.Progress is HelperStepProgress.Applied or HelperStepProgress.Restoring
                or HelperStepProgress.Restored;
            if (step.AppliedState is { } applied)
            {
                if ((!needsAppliedState && step.Progress != HelperStepProgress.RollbackConflict) ||
                    applied.Receipt != step.ApplyReceipt || applied.Value != step.Desired)
                    throw new IOException("Invalid helper journal apply receipt.");
            }
            else if (needsAppliedState)
            {
                throw new IOException("Missing helper journal apply receipt.");
            }
        }
    }
}
