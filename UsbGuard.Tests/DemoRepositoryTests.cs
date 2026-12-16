using System.Data;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;
using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public class DemoRepositoryTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), "UsbGuard-demo-test-" + Guid.NewGuid().ToString("N"));

    string Database => Path.Combine(root, "test.db");
    DemoRepository Open() => new(root, Database);

    static DemoImport Import(DemoRepository repo) =>
        new(repo, (_, input, _) => Task.FromResult(DemoFixtureTests.InflatePixels(input)));

    [Fact]
    public async Task UsbPngIntakeUsesOnlyTheSelectedSnapshotsAndAuditsRejectedFiles()
    {
        using var repo = Open();
        byte[] golden = await DemoFixtures.ReadAsync(DemoFixtures.Get(DemoFixtureId.GoldCircle), CancellationToken.None);
        byte[] fake = await DemoFixtures.ReadAsync(DemoFixtures.Get(DemoFixtureId.TextFake), CancellationToken.None);
        var snapshots = new Dictionary<string, byte[]>
        {
            ["gold-circle.png"] = golden,
            ["text-fake.png"] = fake,
            ["green-square.png"] = fake
        };
        var origin = new DemoOrigin(false, Guid.NewGuid(), DecisionReason.AllowedOnce);
        var run = await Import(repo).RunUsbPngAsync(
            ["gold-circle.png", "text-fake.png", "green-square.png", "note.txt", "notes.pdf"],
            (name, _) => Task.FromResult(snapshots[name]), static () => true, origin, CancellationToken.None);

        Assert.Equal(origin, repo.Reload(run.Id).Origin);
        Assert.Equal(origin, repo.ReadReport(run.Id).Origin);
        Assert.Equal("gold-circle.png", Assert.Single(run.Results, item => item.CanOpen).Name);
        Assert.Equal("2CF6813CE2B0E5F89CFAB1214639C90E3EB6FC7F2BB589808948A5B2BB504535",
            run.Results.Single(item => item.Name == "green-square.png").InputHash);
        Assert.Equal(["note.txt", "notes.pdf"], repo.Reload(run.Id).Results
            .Where(item => item.InputHash is null).Select(item => item.Name).Order().ToArray());
        Assert.True(repo.VerifyAudit().Valid);
        Assert.Equal([DemoFixtureId.GoldCircle], repo.PrepareView(run).Fixtures);
    }

    [Fact]
    public async Task CorruptAndOversizePngsCannotReachTheWorker()
    {
        using var repo = Open();
        byte[] corrupt = await DemoFixtures.ReadAsync(DemoFixtures.Get(DemoFixtureId.GoldCircle), CancellationToken.None);
        corrupt[^1] ^= 1;
        var origin = new DemoOrigin(true, Guid.NewGuid(), DecisionReason.AllowedOnce);
        var import = new DemoImport(repo, (_, _, _) => throw new InvalidOperationException("Unexpected worker invocation"));

        var run = await import.RunUsbPngAsync(["gold-circle.png", "green-square.png"], async (name, cancel) =>
        {
            if (name == "gold-circle.png") return corrupt;
            using var stream = new MemoryStream(new byte[LabPngSnapshot.MaxInputBytes + 1]);
            return await LabPngSnapshot.ReadAsync(stream, static () => true, cancel);
        }, static () => true, origin, CancellationToken.None);

        Assert.All(run.Results, item => Assert.False(item.CanOpen));
        Assert.Contains("SHA-256", run.Results[0].Reason);
        Assert.Contains("giới hạn", run.Results[1].Reason);
        Assert.Throws<InvalidDataException>(() => repo.PrepareView(run));
    }

    [Fact]
    public async Task UsbPngIntakeCannotPublishAfterAnAttachmentChangeDuringProcessing()
    {
        using var repo = Open();
        byte[] golden = await DemoFixtures.ReadAsync(DemoFixtures.Get(DemoFixtureId.GoldCircle), CancellationToken.None);
        bool attached = true;
        var import = new DemoImport(repo, (_, source, _) =>
        {
            attached = false;
            return Task.FromResult(DemoFixtureTests.InflatePixels(source));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => import.RunUsbPngAsync(["gold-circle.png"],
            (_, _) => Task.FromResult(golden), () => attached, new DemoOrigin(false, Guid.NewGuid(), DecisionReason.Remembered),
            CancellationToken.None));
        Assert.Null(repo.Latest());
        Assert.Empty(Directory.GetDirectories(Path.Combine(root, "staging")));
        Assert.Empty(Directory.GetDirectories(Path.Combine(root, "published")));
    }

    [Fact]
    public async Task UsbDetachWhileReadingSecondSnapshotDiscardsFirstStagedOutput()
    {
        using var repo = Open();
        const string driveRoot = @"E:\";
        var drive = new DeviceSnapshot(Guid.Empty, "PnP-A", "1234", "5678", null, driveRoot, true, "volume-A");
        var sessions = new AttachmentSessions();
        using var source = new UsbDeviceSourceTests.FakeUsbDeviceSource
        {
            Lookup = _ => new UsbDriveInfo("USB", "", drive, [drive.PnpInstanceId])
        };
        source.VolumeChanged += sessions.RecordVolumeChange;
        source.Start();
        var attached = Assert.Single(sessions.Refresh([drive]));
        Assert.True(sessions.AllowOnce(attached.SessionId));
        var approval = sessions.BeginImport(attached.SessionId, remembered: false);
        Assert.Equal(DecisionReason.AllowedOnce, approval);
        var revision = sessions.VolumeRevision(driveRoot);
        bool SameAttachment() => sessions.IsCurrentVolume(attached, revision, source);
        var origin = new DemoOrigin(false, attached.SessionId, approval);
        int workerCalls = 0;
        var import = new DemoImport(repo, (_, input, _) =>
        {
            workerCalls++;
            return Task.FromResult(DemoFixtureTests.InflatePixels(input));
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => import.RunUsbPngAsync(
            ["gold-circle.png", "green-square.png"], async (name, token) =>
            {
                if (name == "green-square.png")
                {
                    Assert.Single(Directory.GetFiles(Path.Combine(root, "staging"), "*", SearchOption.AllDirectories));
                    using var snapshot = new DetachingSnapshot(() => source.RaiseVolumeChanged(driveRoot));
                    return await LabPngSnapshot.ReadAsync(snapshot, SameAttachment, token);
                }
                return await DemoFixtures.ReadAsync(DemoFixtures.Get(DemoFixtureId.GoldCircle), token);
            }, SameAttachment, origin, CancellationToken.None));

        Assert.Equal(1, workerCalls);
        Assert.True(sessions.TryApplyVolumeChange(out _));
        Assert.False(sessions.IsReadable(attached.SessionId));
        Assert.Null(repo.Latest());
        Assert.Empty(Directory.GetDirectories(Path.Combine(root, "staging")));
        Assert.Empty(Directory.GetDirectories(Path.Combine(root, "published")));
        Assert.True(repo.VerifyAudit().Valid);
    }

    sealed class DetachingSnapshot(Action detach) : MemoryStream([1, 2, 3])
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = base.ReadAsync(buffer, cancellationToken);
            detach();
            return read;
        }
    }

    [Fact]
    public async Task LaunchUsesOnlyTwoVerifiedFilesAndRestartsWithPendingLease()
    {
        Guid leaseId;
        string share;
        using (var repo = Open())
        {
            var run = await Import(repo).RunAsync([DemoFixtureId.GoldCircle, DemoFixtureId.GreenSquare, DemoFixtureId.TextFake],
                CancellationToken.None);
            Assert.Equal(2, run.Results.Count(result => result.CanOpen));
            Assert.Equal("Chữ ký PNG không hợp lệ. [fixture-rules/v1: Detected]",
                run.Results.Single(r => r.FixtureId == DemoFixtureId.TextFake).Reason);
            var lease = repo.PrepareView(run);
            Assert.Equal(new[] { DemoFixtureId.GoldCircle, DemoFixtureId.GreenSquare }, lease.Fixtures);
            Assert.Equal(new[] { "gold-circle.png", "green-square.png" },
                Directory.GetFiles(lease.SharePath).Select(Path.GetFileName).Order().ToArray());
            Assert.Throws<InvalidOperationException>(() => repo.PrepareView(run));
            repo.RecordLaunchRequested(lease.Id);
            string[] states = repo.GetHistory().Rows.Cast<DataRow>().Select(row => (string)row["Windows Sandbox"]).ToArray();
            Assert.Equal(new[] { "Đã yêu cầu mở", "Đã yêu cầu mở", "" }, states);
            leaseId = lease.Id;
            share = lease.SharePath;
        }

        string mappedRoot = Path.Combine(root, "mapped");
        using var restart = new DemoRepository(root, Database, mappedRoot);
        Assert.Equal(leaseId, restart.ActiveLeaseId());
        Assert.True(Directory.Exists(share));
        Assert.False(restart.TryConfirmViewClosed(leaseId, SandboxSessionState.Running, DateTimeOffset.UtcNow.AddMinutes(1)));
        Assert.False(restart.TryConfirmViewClosed(leaseId, SandboxSessionState.Unknown, DateTimeOffset.UtcNow.AddMinutes(1)));
        Assert.False(restart.TryConfirmViewClosed(leaseId, SandboxSessionState.NoRunning, DateTimeOffset.UtcNow));
        Assert.True(Directory.Exists(share));
        Assert.True(restart.TryConfirmViewClosed(leaseId, SandboxSessionState.NoRunning, DateTimeOffset.UtcNow.AddMinutes(1)));
        Assert.Null(restart.ActiveLeaseId());
        Assert.False(Directory.Exists(share));
        var next = restart.PrepareView(restart.Latest()!);
        Assert.NotEqual(leaseId, next.Id);
        Assert.Equal(mappedRoot, Directory.GetParent(Directory.GetParent(next.SharePath)!.FullName)!.FullName);
        restart.RecordLaunchFailed(next.Id);
        Assert.Null(restart.ActiveLeaseId());
        Assert.Equal(2, restart.Latest()!.Results.Count(result => result.CanOpen));
    }

    [Fact]
    public async Task RejectedSameCountSwapKeepsTheDisplayedGroupIdentity()
    {
        using var repo = Open();
        var run = await Import(repo).RunAsync([DemoFixtureId.GoldCircle, DemoFixtureId.GreenSquare], CancellationToken.None);
        string export = Path.Combine(root, "published", run.Id.ToString("N"));
        string green = Path.Combine(export, "green-square.png");
        byte[] greenBytes = File.ReadAllBytes(green);
        File.Delete(green);
        var displayed = repo.Reload(run.Id);
        Assert.Equal(DemoFixtureId.GoldCircle, Assert.Single(displayed.Results, item => item.CanOpen).FixtureId);
        File.Delete(Path.Combine(export, "gold-circle.png"));
        File.WriteAllBytes(green, greenBytes);
        Assert.Throws<InvalidDataException>(() => repo.PrepareView(displayed));
        Assert.Null(repo.ActiveLeaseId());
    }

    [Fact]
    public async Task OutputAndDatabaseTamperingCannotMakeAnUnlistedFileOpenable()
    {
        using var repo = Open();
        var run = await Import(repo).RunAsync([DemoFixtureId.GoldCircle], CancellationToken.None);
        byte[] changed = await DemoFixtures.ReadAsync(DemoFixtures.Get(DemoFixtureId.GreenSquare), CancellationToken.None);
        string output = Path.Combine(root, "published", run.Id.ToString("N"), "gold-circle.png");
        File.WriteAllBytes(output, changed);
        using (var db = new SqliteConnection($"Data Source={Database};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE demo_result SET output_hash=$hash";
            command.Parameters.AddWithValue("$hash", DemoFixtureManifest.Hash(changed));
            command.ExecuteNonQuery();
        }
        Assert.False(Assert.Single(repo.Reload(run.Id).Results).CanOpen);
        Assert.Throws<InvalidDataException>(() => repo.PrepareView(run));
        Assert.Null(repo.ActiveLeaseId());
    }

    [Fact]
    public async Task FailedDatabaseTransactionLeavesNoPublishedResultAfterRestart()
    {
        using (var repo = Open())
        {
            using (var db = new SqliteConnection($"Data Source={Database};Pooling=False"))
            {
                db.Open();
                using var trigger = db.CreateCommand();
                trigger.CommandText = """
                    CREATE TRIGGER fail_second_fixture BEFORE INSERT ON demo_result
                    WHEN NEW.fixture = 1 BEGIN SELECT RAISE(ABORT, 'fixture save failure'); END
                    """;
                trigger.ExecuteNonQuery();
            }
            await Assert.ThrowsAsync<SqliteException>(() => Import(repo)
                .RunAsync([DemoFixtureId.GoldCircle, DemoFixtureId.GreenSquare], CancellationToken.None));
            Assert.Null(repo.Latest());
            Assert.Single(Directory.GetDirectories(Path.Combine(root, "published")));
        }
        string mappedRoot = Path.Combine(root, "mapped");
        using var restart = new DemoRepository(root, Database, mappedRoot);
        Assert.Null(restart.Latest());
        Assert.Empty(Directory.GetDirectories(Path.Combine(root, "published")));
    }

    [Fact]
    public async Task CancelledBatchAndBadWorkerResultsAreNeverOpenable()
    {
        using var repo = Open();
        int calls = 0;
        using var stop = new CancellationTokenSource();
        var cancelled = new DemoImport(repo, (_, input, _) =>
        {
            calls++;
            stop.Cancel();
            return Task.FromResult(DemoFixtureTests.InflatePixels(input));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            cancelled.RunAsync([DemoFixtureId.GoldCircle, DemoFixtureId.GreenSquare], stop.Token));
        Assert.Equal(1, calls);
        Assert.Null(repo.Latest());
        Assert.Empty(Directory.GetDirectories(Path.Combine(root, "staging")));
        var wrong = new DemoImport(repo, (_, _, _) => Task.FromResult(new byte[96 * 96 * 4]));
        var run = await wrong.RunAsync([DemoFixtureId.GoldCircle], CancellationToken.None);
        Assert.False(Assert.Single(run.Results).CanOpen);
        Assert.Throws<InvalidDataException>(() => repo.PrepareView(run));
    }

    [Theory]
    [InlineData("exit", "Worker lỗi hoặc kết quả khác mẫu đã duyệt.")]
    [InlineData("timeout", "Worker vượt thời gian cho phép.")]
    [InlineData("partial", "Worker lỗi hoặc kết quả khác mẫu đã duyệt.")]
    [InlineData("excess", "Worker lỗi hoặc kết quả khác mẫu đã duyệt.")]
    public async Task WorkerFailureRecordsRejectionAndPublishesOnlyVerifiedSibling(string failure, string reason)
    {
        using var repo = Open();
        var import = new DemoImport(repo, (fixture, input, _) =>
        {
            if (fixture.Id == DemoFixtureId.GreenSquare)
                return Task.FromResult(DemoFixtureTests.InflatePixels(input));

            return failure switch
            {
                "exit" => Task.FromException<byte[]>(new InvalidDataException("Worker exited unsuccessfully.")),
                "timeout" => Task.FromException<byte[]>(new OperationCanceledException()),
                "partial" => Task.FromResult(DemoFixtureTests.InflatePixels(input)[..^1]),
                "excess" => Task.FromResult<byte[]>([..DemoFixtureTests.InflatePixels(input), 0]),
                _ => throw new ArgumentOutOfRangeException(nameof(failure))
            };
        });

        var run = await import.RunAsync([DemoFixtureId.GoldCircle, DemoFixtureId.GreenSquare], CancellationToken.None);
        var rejected = Assert.Single(repo.Reload(run.Id).Results, item => !item.CanOpen);
        Assert.Equal(DemoFixtureId.GoldCircle, rejected.FixtureId);
        Assert.StartsWith(reason, rejected.Reason);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(root, "staging")));

        var exported = Assert.Single(Directory.GetFiles(Path.Combine(root, "published", run.Id.ToString("N"))));
        Assert.Equal("green-square.png", Path.GetFileName(exported));
        var lease = repo.PrepareView(run);
        Assert.Equal(DemoFixtureId.GreenSquare, Assert.Single(lease.Fixtures));
        Assert.Equal("green-square.png", Path.GetFileName(Assert.Single(Directory.GetFiles(lease.SharePath))));
    }

    [Fact]
    public async Task RasterPdfAndPngArePublishedTogetherWithoutCopyingTheInputPdf()
    {
        using var repo = Open();
        var import = new DemoImport(repo, (fixture, input, _) => Task.FromResult(fixture.IsPdf
            ? new byte[DemoFixtureManifest.PdfPayloadLength] : DemoFixtureTests.InflatePixels(input)));
        var origin = new DemoOrigin(true, Guid.NewGuid(), DecisionReason.AllowedOnce);
        var run = await import.RunSimulatedAsync([DemoFixtureId.RasterPdf, DemoFixtureId.GoldCircle, DemoFixtureId.TextFake],
            origin, static () => true, CancellationToken.None);
        Assert.Equal(origin, repo.ReadReport(run.Id).Origin);
        Assert.False(Assert.Single(run.Results, item => item.FixtureId == DemoFixtureId.TextFake).CanOpen);
        var pdf = Assert.Single(run.Results, item => item.FixtureId == DemoFixtureId.RasterPdf);
        Assert.True(pdf.CanOpen);
        Assert.NotEqual(pdf.InputHash, pdf.OutputHash);
        var lease = repo.PrepareView(run);
        Assert.Equal(new[] { "gold-circle.png", "raster-sample.pdf" },
            Directory.GetFiles(lease.SharePath).Select(Path.GetFileName).Order().ToArray());
        byte[] output = File.ReadAllBytes(Path.Combine(lease.SharePath, pdf.Name));
        Assert.Equal(pdf.OutputHash, DemoFixtureManifest.Hash(output));
        Assert.StartsWith("%PDF-1.4", Encoding.ASCII.GetString(output, 0, 8));
        var config = XDocument.Parse(SandboxLauncher.BuildConfiguration(lease.SharePath, lease.Fixtures));
        string command = Assert.Single(config.Descendants("Command")).Value;
        string script = Encoding.Unicode.GetString(Convert.FromBase64String(command.Split(' ')[^1]));
        Assert.Contains("raster-sample.pdf", script);
        Assert.Contains("Start-Process -FilePath", script);
        Assert.Equal("Disable", (string?)config.Root!.Element("Networking"));
    }

    [Fact]
    public async Task RasterPdfWithForgedDatabaseHashCannotOpen()
    {
        using var repo = Open();
        var import = new DemoImport(repo, (_, _, _) => Task.FromResult(new byte[DemoFixtureManifest.PdfPayloadLength]));
        var run = await import.RunAsync([DemoFixtureId.RasterPdf], CancellationToken.None);
        var original = Assert.Single(run.Results);
        Assert.True(original.CanOpen);
        byte[] replacement = "%PDF-1.4\nfixture replaced"u8.ToArray();
        string path = Path.Combine(root, "published", run.Id.ToString("N"), original.Name);
        File.WriteAllBytes(path, replacement);
        using (var db = new SqliteConnection($"Data Source={Database};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE demo_result SET output_hash=$hash";
            command.Parameters.AddWithValue("$hash", DemoFixtureManifest.Hash(replacement));
            command.ExecuteNonQuery();
        }
        var displayed = repo.Reload(run.Id);
        Assert.False(Assert.Single(displayed.Results).CanOpen);
        Assert.Throws<InvalidDataException>(() => repo.PrepareView(displayed));
    }

    [Fact]
    public async Task PartialRasterPdfPayloadIsRejected()
    {
        using var repo = Open();
        var import = new DemoImport(repo, (_, _, _) => Task.FromResult(new byte[DemoFixtureManifest.PdfPayloadLength - 1]));
        var run = await import.RunAsync([DemoFixtureId.RasterPdf], CancellationToken.None);
        Assert.False(Assert.Single(repo.Reload(run.Id).Results).CanOpen);
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "published", run.Id.ToString("N"))));
    }

    [Fact]
    public void SandboxConfigurationMapsOneReadOnlyGroupAndOpensOnlyItsPngs()
    {
        string path = Path.Combine(root, "one & two");
        var config = XDocument.Parse(SandboxLauncher.BuildConfiguration(path, [DemoFixtureId.GoldCircle]));
        Assert.Equal("Disable", (string?)config.Root!.Element("Networking"));
        Assert.Equal("Disable", (string?)config.Root.Element("ClipboardRedirection"));
        var map = Assert.Single(config.Descendants("MappedFolder"));
        Assert.Equal("true", (string?)map.Element("ReadOnly"));
        Assert.Equal(path, (string?)map.Element("HostFolder"));
        string command = Assert.Single(config.Descendants("Command")).Value;
        string script = Encoding.Unicode.GetString(Convert.FromBase64String(command.Split(' ')[^1]));
        Assert.Contains("gold-circle.png", script);
        Assert.DoesNotContain("green-square.png", script);
        Assert.DoesNotContain("text-fake.png", script);
        Assert.Contains("PictureBox", script);
        Assert.Throws<InvalidDataException>(() => SandboxLauncher.BuildConfiguration(path, [DemoFixtureId.TextFake]));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
