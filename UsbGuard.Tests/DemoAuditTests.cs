using Microsoft.Data.Sqlite;
using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public class DemoAuditTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), "UsbGuard-audit-test-" + Guid.NewGuid().ToString("N"));
    string Database => Path.Combine(root, "audit.db");
    DemoRepository Open(string workspace = "demo") => new(Path.Combine(root, workspace), Database);

    static Task<DemoRun> Record(DemoRepository repo) =>
        new DemoImport(repo, (_, source, _) => Task.FromResult(DemoFixtureTests.InflatePixels(source)))
            .RunAsync([DemoFixtureId.GoldCircle], CancellationToken.None);

    [Fact]
    public void CanonicalV1SeparatesNullEmptyAndUnicodeLengths()
    {
        Assert.Equal("03000000FFFFFFFF0000000002000000C3A9", Convert.ToHexString(DemoAudit.EncodeFields(null, "", "é")));
        Assert.NotEqual(Convert.ToHexString(DemoAudit.EncodeFields("a|", "b")), Convert.ToHexString(DemoAudit.EncodeFields("a", "|b")));
    }

    [Fact]
    public async Task RealDemoTransitionsAreAppendedOnceAndVerifiedAgainstCurrentRows()
    {
        using var repo = Open();
        var run = await Record(repo);
        var view = repo.PrepareView(run);
        repo.RecordLaunchRequested(view.Id);
        repo.RecordLaunchRequested(view.Id);
        Assert.True(repo.TryConfirmViewClosed(view.Id, SandboxSessionState.NoRunning, DateTimeOffset.UtcNow.AddMinutes(1)));

        var check = repo.VerifyAudit();
        Assert.True(check.Valid);
        Assert.Equal(6, check.Events);
        Assert.Equal("initialized,recorded,recorded,prepared,launch-requested,closed", Operations());
    }

    [Theory]
    [InlineData("UPDATE demo_audit SET operation='edited' WHERE seq=2")]
    [InlineData("DELETE FROM demo_audit WHERE seq=2")]
    [InlineData("DELETE FROM demo_audit WHERE seq=(SELECT MAX(seq) FROM demo_audit)")]
    [InlineData("UPDATE demo_result SET reason='edited without editing the chain'")]
    [InlineData("DELETE FROM demo_result")]
    public async Task EditsAndInteriorDeletesAreDetected(string sql)
    {
        using var repo = Open();
        await Record(repo);
        Assert.True(repo.VerifyAudit().Valid);
        Execute(sql);
        Assert.False(repo.VerifyAudit().Valid);
    }

    [Fact]
    public async Task EditedPngDecisionCannotBeSharedWithSandbox()
    {
        using var repo = Open();
        var run = await Record(repo);
        Execute("UPDATE demo_result SET reason='tampered'");

        Assert.Throws<InvalidDataException>(() => repo.PrepareView(run));
        Assert.Null(repo.ActiveLeaseId());
        Assert.Empty(Directory.GetDirectories(Path.Combine(root, "demo", "views")));
    }

    [Fact]
    public async Task SimulationSourcePersistsAndIsCoveredByTheAudit()
    {
        using (var repo = Open())
            await Record(repo);

        using var reopened = Open();
        Assert.Equal("USB mô phỏng", Assert.Single(reopened.GetHistory().Rows.Cast<System.Data.DataRow>())["Nguồn"]);
        Assert.True(reopened.VerifyAudit().Valid);

        Execute("UPDATE demo_run SET source='windows'");
        Assert.False(reopened.VerifyAudit().Valid);
    }

    [Fact]
    public async Task ReportReadsOnlySelectedRunAndIncludesItsStoredDecisions()
    {
        using var repo = Open();
        var import = new DemoImport(repo, (_, source, _) => Task.FromResult(DemoFixtureTests.InflatePixels(source)));
        var selected = await import.RunAsync([DemoFixtureId.GoldCircle, DemoFixtureId.TextFake], CancellationToken.None);
        var view = repo.PrepareView(selected);
        repo.RecordLaunchRequested(view.Id);
        var other = await import.RunAsync([DemoFixtureId.GreenSquare], CancellationToken.None);

        var report = repo.ReadReport(selected.Id);
        Assert.Equal(selected.Id, report.RunId);
        Assert.NotEqual(other.Id, report.RunId);
        Assert.False(string.IsNullOrWhiteSpace(report.AppVersion));
        Assert.Equal(repo.VerifyAudit().Events, report.AuditEvents);
        Assert.Equal(selected.Results.ToArray(), report.Files.Select(file => file.Result).ToArray());
        Assert.Equal("Đã yêu cầu mở", Assert.Single(report.Files, file => file.Result.CanOpen).SandboxStatus);
        Assert.Empty(Assert.Single(report.Files, file => !file.Result.CanOpen).SandboxStatus);
    }

    [Theory]
    [InlineData("UPDATE demo_result SET reason='tampered'")]
    [InlineData("UPDATE demo_run SET app_version='tampered'")]
    [InlineData("UPDATE demo_run SET app_version=NULL")]
    public async Task ReportRefusesChangesOutsideItsAuditedSnapshot(string sql)
    {
        using var repo = Open();
        var run = await Record(repo);
        Execute(sql);

        Assert.False(repo.VerifyAudit().Valid);
        Assert.Throws<InvalidDataException>(() => repo.ReadReport(run.Id));
    }

    [Fact]
    public async Task MatchingTailAndSourceDeletionRequiresAnIndependentCheckpoint()
    {
        using var repo = Open();
        await Record(repo);
        Execute("DELETE FROM demo_result; DELETE FROM demo_run; DELETE FROM demo_audit WHERE seq>1");
        var check = repo.VerifyAudit();
        Assert.True(check.Valid);
        Assert.Equal(1, check.Events);
    }

    [Fact]
    public async Task SourceAndAuditRollBackTogetherAndConcurrentTransactionsAppendInOrder()
    {
        using var one = Open("one");
        using var two = Open("two");
        Execute("""
            CREATE TRIGGER fail_decision_audit BEFORE INSERT ON demo_audit WHEN NEW.entity='decision'
            BEGIN SELECT RAISE(ABORT,'audit write interrupted'); END
            """);
        await Assert.ThrowsAsync<SqliteException>(() => Record(one));
        Assert.Null(one.Latest());
        Assert.Equal("initialized", Operations());
        Execute("DROP TRIGGER fail_decision_audit");

        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() => Record(i % 2 == 0 ? one : two))));
        var check = one.VerifyAudit();
        Assert.True(check.Valid);
        Assert.Equal(17, check.Events);
    }

    [Fact]
    public async Task LeaseTransitionRemainsPreparedWhenItsAuditInsertFails()
    {
        using var repo = Open();
        var view = repo.PrepareView(await Record(repo));
        Execute("""
            CREATE TRIGGER fail_launch_audit BEFORE INSERT ON demo_audit WHEN NEW.operation='launch-requested'
            BEGIN SELECT RAISE(ABORT,'audit write interrupted'); END
            """);
        Assert.Throws<SqliteException>(() => repo.RecordLaunchRequested(view.Id));
        Assert.Equal("Prepared", Read("SELECT status FROM demo_view"));
        Assert.True(Directory.Exists(view.SharePath));
        Assert.True(repo.VerifyAudit().Valid);
        Execute("DROP TRIGGER fail_launch_audit");
        repo.RecordLaunchRequested(view.Id);
        Assert.Equal("LaunchRequested", Read("SELECT status FROM demo_view"));
        Assert.True(repo.VerifyAudit().Valid);
    }

    [Fact]
    public void OldHistoryKeepsItsRowsAndIsObservedOnceAtMigration()
    {
        Directory.CreateDirectory(root);
        Execute("""
            CREATE TABLE demo_run(id TEXT PRIMARY KEY, time TEXT NOT NULL);
            CREATE TABLE demo_result(run_id TEXT NOT NULL, fixture INTEGER NOT NULL, input_hash TEXT, output_hash TEXT,
               reason TEXT NOT NULL, PRIMARY KEY(run_id,fixture));
            INSERT INTO demo_run VALUES ('1a63df26aaac4f7f882ccec21574b62d','2023-04-01T00:00:00.0000000+00:00');
            INSERT INTO demo_result VALUES ('1a63df26aaac4f7f882ccec21574b62d',2,'original-legacy-input',NULL,'old result');
            """);
        using (var repo = Open())
        {
            Assert.Equal("old result", Assert.Single(repo.Latest()!.Results).Reason);
            Assert.Equal(1, repo.GetHistory().Rows.Count);
            Assert.Equal("Lịch sử cũ", repo.GetHistory().Rows[0]["Nguồn"]);
            Assert.Null(repo.ReadReport(repo.Latest()!.Id).AppVersion);
            Assert.True(repo.VerifyAudit().Valid);
            Assert.Equal("initialized,legacy-observed,legacy-observed", Operations());
            Assert.NotEqual("2023-04-01T00:00:00.0000000+00:00", Read("SELECT recorded_at FROM demo_audit WHERE entity='run'"));
        }
        using (var restart = Open())
        {
            Assert.Equal(3, restart.VerifyAudit().Events);
            Execute("DELETE FROM demo_audit");
        }
        using var again = Open();
        Assert.False(again.VerifyAudit().Valid);
    }

    string Operations() => Read("SELECT group_concat(operation,',') FROM (SELECT operation FROM demo_audit ORDER BY seq)");

    string Read(string sql)
    {
        using var db = Connection();
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        return Assert.IsType<string>(cmd.ExecuteScalar());
    }

    void Execute(string sql)
    {
        using var db = Connection();
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    SqliteConnection Connection()
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Database, Pooling = false }.ToString());
        db.Open();
        return db;
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
