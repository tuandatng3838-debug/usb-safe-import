using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public class ImportServiceSessionTests
{
    const string User = "S-1-5-21-111-222-333-1001";
    const string OtherUser = "S-1-5-21-111-222-333-1002";
    const string Service = "S-1-5-80-100";
    const string FileName = "gold-circle.png";

    [Fact]
    public async Task ServiceCanReadTheSameFileDeniedToExplorerAndRollbackRestoresExplorer()
    {
        var fixture = DemoFixtures.Get(DemoFixtureId.GoldCircle);
        var bytes = await DemoFixtures.ReadAsync(fixture, CancellationToken.None);
        var storage = new VirtualStorage(() => new MemoryStream(bytes));
        var session = Session(storage);
        var file = Assert.Single(session.List(User));

        Assert.Throws<UnauthorizedAccessException>(() => storage.OpenAs(User, storage.Mount, file.Name));
        var snapshot = await session.ReadAsync(User, file.Id, CancellationToken.None);

        Assert.Equal(bytes, snapshot.Bytes);
        Assert.Equal(fixture.InputHash, snapshot.Sha256);
        Assert.Equal(new[] { User, Service }, storage.ReadIdentities);

        storage.RestrictReads = false;
        using var explorer = storage.OpenAs(User, storage.Mount, file.Name);
        using var restored = new MemoryStream();
        await explorer.CopyToAsync(restored);
        Assert.Equal(bytes, restored.ToArray());
    }

    [Fact]
    public async Task FileIdsAreBoundToTheOwnerSessionAndMount()
    {
        var storage = new VirtualStorage(() => throw new InvalidOperationException("Unexpected read."));
        var session = Session(storage);
        var other = Session(storage, OtherUser);
        var file = Assert.Single(session.List(User));

        Assert.Throws<UnauthorizedAccessException>(() => session.List(OtherUser));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => session.ReadAsync(OtherUser, file.Id, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => other.ReadAsync(OtherUser, file.Id, CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => session.ReadAsync(User, Guid.NewGuid(), CancellationToken.None));

        session.Close();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.ReadAsync(User, file.Id, CancellationToken.None));

        var stale = Session(storage);
        var staleFile = Assert.Single(stale.List(User));
        storage.Mount = storage.Mount with { AttachmentId = Guid.NewGuid() };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stale.ReadAsync(User, staleFile.Id, CancellationToken.None));
        Assert.Empty(storage.ReadIdentities);
    }

    [Fact]
    public async Task SnapshotQuotaRejectsOversizedContent()
    {
        var storage = new VirtualStorage(() => new MemoryStream(new byte[LabPngSnapshot.MaxInputBytes + 1]));
        var session = Session(storage);
        var file = Assert.Single(session.List(User));

        await Assert.ThrowsAsync<PngInputLimitException>(() => session.ReadAsync(User, file.Id, CancellationToken.None));
    }

    [Fact]
    public async Task ServiceImportValidatesEveryFileIdBeforeReadingAndPublishesOnlyApprovedResults()
    {
        var fixture = DemoFixtures.Get(DemoFixtureId.GoldCircle);
        var bytes = await DemoFixtures.ReadAsync(fixture, CancellationToken.None);
        var storage = new VirtualStorage(() => new MemoryStream(bytes));
        var session = Session(storage);
        var file = Assert.Single(session.List(User));
        string root = Path.Combine(Path.GetTempPath(), "UsbGuard-service-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var repository = new DemoRepository(root, Path.Combine(root, "test.db"));
            var import = new DemoImport(repository, (_, _, _) => throw new InvalidOperationException("Unexpected worker call."),
                new RejectingEngine());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => session.ImportAsync(OtherUser, [file.Id], import, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => session.ImportAsync(User, [file.Id, Guid.NewGuid()], import, CancellationToken.None));
            Assert.Empty(storage.ReadIdentities);
            Assert.Null(repository.Latest());

            var run = await session.ImportAsync(User, [file.Id], import, CancellationToken.None);
            Assert.False(Assert.Single(run.Results).CanOpen);
            Assert.Equal(fixture.InputHash, Assert.Single(run.Results).InputHash);
            Assert.Empty(Directory.GetFiles(Path.Combine(root, "published"), "*", SearchOption.AllDirectories));
            Assert.Single(storage.ReadIdentities);
            Assert.False(session.IsCurrent());
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.ImportAsync(User, [file.Id], import, CancellationToken.None));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    sealed class RejectingEngine : IScanEngine
    {
        public string Name => "RejectingEngine";
        public Task<ScanOutcome> ScanAsync(ScanInput input, CancellationToken cancel) =>
            Task.FromResult(new ScanOutcome(ScanStatus.Detected));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InterruptedServiceReadCannotPublishAnOutput(bool detach)
    {
        string root = Path.Combine(Path.GetTempPath(), "UsbGuard-service-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var fixture = DemoFixtures.Get(DemoFixtureId.GoldCircle);
            var bytes = await DemoFixtures.ReadAsync(fixture, CancellationToken.None);
            var storage = new VirtualStorage(() => new MemoryStream(bytes));
            storage.Open = () => new InterruptedRead(bytes, () =>
            {
                if (detach) storage.Mount = storage.Mount with { AttachmentId = Guid.NewGuid() };
                else throw new IOException("Simulated read error after the first byte.");
            });
            var session = Session(storage);
            var file = Assert.Single(session.List(User));
            using var repository = new DemoRepository(root, Path.Combine(root, "test.db"));
            var import = new DemoImport(repository, (_, _, _) => throw new InvalidOperationException("Unexpected worker call."));
            Task<DemoRun> Run() => import.RunUsbPngAsync([file.Name],
                async (_, token) => (await session.ReadAsync(User, file.Id, token)).Bytes,
                session.IsCurrent, new DemoOrigin(false, storage.Mount.AttachmentId, DecisionReason.AllowedOnce),
                CancellationToken.None);

            if (detach)
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(Run);
                Assert.Null(repository.Latest());
                Assert.Empty(Directory.GetDirectories(Path.Combine(root, "published")));
            }
            else
            {
                var rejected = Assert.Single((await Run()).Results);
                Assert.False(rejected.CanOpen);
                Assert.Null(rejected.OutputHash);
                Assert.Empty(Directory.GetFiles(Path.Combine(root, "published"), "*", SearchOption.AllDirectories));
            }
            Assert.Empty(Directory.GetDirectories(Path.Combine(root, "staging")));
            Assert.True(repository.VerifyAudit().Valid);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    static ImportServiceSession Session(VirtualStorage storage, string owner = User) =>
        new(owner, storage.Mount, storage, [FileName]);

    sealed class VirtualStorage(Func<Stream> open) : IImportSessionStorage
    {
        public Func<Stream> Open { get; set; } = open;
        public ImportMount Mount { get; set; } = new(Guid.NewGuid(), "SIMULATED-VOLUME");
        public bool RestrictReads { get; set; } = true;
        public List<string> ReadIdentities { get; } = new();

        public bool IsCurrent(ImportMount mount) => mount == Mount;
        public Stream OpenRead(ImportMount mount, string fileName) => OpenAs(Service, mount, fileName);
        public Stream OpenAs(string identity, ImportMount mount, string name)
        {
            ReadIdentities.Add(identity);
            if (!IsCurrent(mount) || name != FileName || (RestrictReads && identity != Service))
                throw new UnauthorizedAccessException();
            return Open();
        }
    }

    sealed class InterruptedRead(byte[] bytes, Action interrupt) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position != 0) interrupt();
            return base.ReadAsync(buffer[..1], cancellationToken);
        }
    }
}
