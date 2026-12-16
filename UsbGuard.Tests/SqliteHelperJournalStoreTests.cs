using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using UsbGuard.Core.Helper;
using Xunit;

namespace UsbGuard.Tests;

public class SqliteHelperJournalStoreTests
{
    [Fact]
    public void CompleteEntrySurvivesReopen()
    {
        using var data = new HelperJournalTestDatastore();
        var entry = NewEntry();
        var updated = ChangeProgress(entry);

        using (var store = data.Open())
        {
            Assert.Null(store.Load(entry.Id));
            store.Save(entry);
            store.Save(updated);
        }

        using var reopened = data.Open();
        var loaded = Assert.IsType<HelperJournalEntry>(reopened.Load(entry.Id));
        Assert.Equal(updated.Id, loaded.Id);
        Assert.Equal(updated.Target, loaded.Target);
        Assert.Equal(updated.BaselineVersion, loaded.BaselineVersion);
        Assert.Equal(updated.Steps.AsEnumerable(), loaded.Steps.AsEnumerable());
        Assert.Null(reopened.Load(Guid.NewGuid()));
    }

    [Theory]
    [InlineData("INSERT")]
    [InlineData("UPDATE")]
    public void AbortedPersistLeavesOnlyCommittedData(string operation)
    {
        using var data = new HelperJournalTestDatastore();
        var committed = NewEntry();
        using (var store = data.Open())
            store.Save(committed);

        data.RejectSave(operation);
        var attempted = operation == "INSERT" ? NewEntry() : ChangeProgress(committed);
        using (var store = data.Open())
            Assert.Throws<IOException>(() => store.Save(attempted));

        using var reopened = data.Open();
        var loaded = Assert.IsType<HelperJournalEntry>(reopened.Load(committed.Id));
        Assert.Equal(committed.Steps.AsEnumerable(), loaded.Steps.AsEnumerable());
        if (operation == "INSERT") Assert.Null(reopened.Load(attempted.Id));
    }

    [Fact]
    public async Task OnlyOneWriterOwnsDatastoreUntilDisposed()
    {
        using var data = new HelperJournalTestDatastore();
        var entry = NewEntry();
        using (var owner = data.Open())
        {
            owner.Save(entry);
            await Task.Run(() => Assert.Throws<IOException>(() => { using var competing = data.Open(); }));
        }

        using var successor = data.Open();
        Assert.NotNull(successor.Load(entry.Id));
        successor.Save(ChangeProgress(entry));
    }

    [Theory]
    [InlineData("PRAGMA user_version = 2")]
    [InlineData("DROP TABLE helper_journal")]
    public void UnsupportedOrMissingSchemaCannotOpen(string sql)
    {
        using var data = new HelperJournalTestDatastore();
        using (data.Open()) { }
        data.Execute(sql);

        Assert.Throws<IOException>(() => { using var store = data.Open(); });

        if (sql.StartsWith("PRAGMA", StringComparison.Ordinal))
        {
            // Repairing the version also checks that the rejected open released the lease.
            data.Execute("PRAGMA user_version = 1");
            using var corrected = data.Open();
            Assert.Null(corrected.Load(Guid.NewGuid()));
        }
    }

    [Fact]
    public void CorruptSqliteFileCannotOpen()
    {
        using var data = new HelperJournalTestDatastore();
        File.WriteAllText(data.DatabasePath, "invalid-not-a-database");

        Assert.Throws<IOException>(() => { using var store = data.Open(); });
        Assert.Equal("invalid-not-a-database", File.ReadAllText(data.DatabasePath));
    }

    [Theory]
    [InlineData("'malformed-json'")]
    [InlineData("json_remove(payload, '$.Steps[0].Before.Value.Text')")]
    [InlineData("json_set(payload, '$.Unexpected', 1)")]
    [InlineData("json_set(payload, '$.Id', 'edc79f57-dc57-491f-b150-b491013d1f9e')")]
    [InlineData("json_set(payload, '$.Steps[0]', json('null'))")]
    [InlineData("json_set(payload, '$.Steps[0].Address.Target', 'out-of-scope')")]
    [InlineData("json_set(payload, '$.Steps[0].Progress', 99)")]
    [InlineData("json_set(payload, '$.Steps[0].AppliedState.Receipt', '8f649236-417c-4439-adc9-1dd1d3c67e30')")]
    public void InvalidJournalDataCannotLoad(string payload)
    {
        using var data = new HelperJournalTestDatastore();
        var entry = ChangeProgress(NewEntry());
        using (var store = data.Open())
            store.Save(entry);
        data.ReplacePayload(payload);

        using var reopened = data.Open();
        Assert.Throws<IOException>(() => reopened.Load(entry.Id));
    }

    [Fact]
    public void AlteredPayloadCannotLoadEvenWhenItsShapeIsValid()
    {
        using var data = new HelperJournalTestDatastore();
        var entry = ChangeProgress(NewEntry());
        using (var store = data.Open())
            store.Save(entry);
        data.Execute("UPDATE helper_journal SET payload = json_set(payload, '$.Steps[0].Before.Value.Text', 'different')");

        using var reopened = data.Open();
        Assert.Throws<IOException>(() => reopened.Load(entry.Id));
    }

    static HelperJournalEntry NewEntry() => new(Guid.NewGuid(), @"USB\FAKE\ONE", "test-v1",
    [
        new(new(@"USB\FAKE\ONE", "access"), new(HelperPolicyValue.Absent, 0, null),
            new("allowed"), Guid.NewGuid(), Guid.NewGuid(), HelperStepProgress.Pending),
        new(new(@"USB\FAKE\ONE", "untouched"), new(new("original"), 4, Guid.NewGuid()),
            new("original"), Guid.NewGuid(), Guid.NewGuid(), HelperStepProgress.Unchanged)
    ]);

    static HelperJournalEntry ChangeProgress(HelperJournalEntry entry)
    {
        var step = entry.Steps[0];
        return entry with
        {
            Steps = entry.Steps.SetItem(0, step with
            {
                Progress = HelperStepProgress.Applied,
                AppliedState = new(step.Desired, 5, step.ApplyReceipt)
            })
        };
    }
}

internal sealed class HelperJournalTestDatastore : IDisposable
{
    readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("usbguard-helper-journal-");

    public string DatabasePath => Path.Combine(directory.FullName, "helper.sqlite");
    public SqliteHelperJournalStore Open() => new(DatabasePath);

    public Guid OnlyTransactionId() => Guid.Parse((string)Run("SELECT transaction_id FROM helper_journal")!);

    public void Execute(string sql) => Run(sql);

    public void ReplacePayload(string expression)
    {
        string payload = (string)Run($"SELECT {expression} FROM helper_journal")!;
        string checksum = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        Run("UPDATE helper_journal SET payload = $payload, checksum = $checksum", command =>
        {
            command.Parameters.AddWithValue("$payload", payload);
            command.Parameters.AddWithValue("$checksum", checksum);
        });
    }

    object? Run(string sql, Action<SqliteCommand>? addParameters = null)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath, Pooling = false, Mode = SqliteOpenMode.ReadWrite
        }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        addParameters?.Invoke(command);
        return command.ExecuteScalar();
    }

    public void RejectSave(string operation) => Execute($"""
        CREATE TRIGGER reject_save AFTER {operation} ON helper_journal
        BEGIN
            SELECT RAISE(ABORT, 'simulated save failure');
        END;
        """);

    public void Dispose() => directory.Delete(recursive: true);
}
