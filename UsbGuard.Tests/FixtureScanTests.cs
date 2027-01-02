using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public sealed class FixtureScanTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), "UsbGuard-fixture-scan-" + Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData(ScanStatus.Detected, false)]
    [InlineData(ScanStatus.Unavailable, false)]
    [InlineData(ScanStatus.Error, false)]
    [InlineData(ScanStatus.TimedOut, false)]
    [InlineData(ScanStatus.Unavailable, true)]
    [InlineData(ScanStatus.Error, true)]
    [InlineData(ScanStatus.TimedOut, true)]
    public async Task UnconfirmedScanBlocksWorkerAndAuditsExactInput(ScanStatus status, bool throws)
    {
        using var repo = new DemoRepository(root, Path.Combine(root, "test.db"));
        var engine = new TestEngine(input =>
        {
            Assert.Equal(DemoFixtureId.GoldCircle, input.FixtureId);
            Assert.Equal(DemoFixtureManifest.Get(input.FixtureId).InputHash, input.Sha256);
            Assert.Equal(input.Sha256, DemoFixtureManifest.Hash(input.Bytes.Span));
            if (!throws) return status;
            throw status switch
            {
                ScanStatus.Unavailable => new UnauthorizedAccessException(),
                ScanStatus.Error => new IOException(),
                ScanStatus.TimedOut => new OperationCanceledException(),
                _ => new InvalidOperationException()
            };
        });
        var import = new DemoImport(repo, (_, _, _) => throw new InvalidOperationException("Worker ran."), engine);

        var run = await import.RunAsync([DemoFixtureId.GoldCircle], CancellationToken.None);
        var result = Assert.Single(repo.Reload(run.Id).Results);
        Assert.False(result.CanOpen);
        Assert.Equal(DemoFixtureManifest.Get(result.FixtureId).InputHash, result.InputHash);
        Assert.Contains($"test/v1: {status}", result.Reason);
        Assert.True(repo.VerifyAudit().Valid);
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "published", run.Id.ToString("N"))));
    }

    [Fact]
    public async Task DefaultRulesAuditApprovalAndRejectionBeforeWorker()
    {
        using var repo = new DemoRepository(root, Path.Combine(root, "test.db"));
        var import = new DemoImport(repo, (fixture, bytes, _) =>
        {
            Assert.Equal(DemoFixtureId.GoldCircle, fixture.Id);
            Assert.True(fixture.IsKnownInput(bytes));
            return Task.FromResult(DemoFixtureTests.InflatePixels(bytes));
        });

        var run = await import.RunAsync([DemoFixtureId.GoldCircle, DemoFixtureId.TextFake], CancellationToken.None);
        var results = repo.Reload(run.Id).Results;
        Assert.Contains("fixture-rules/v1: NoDetection", Assert.Single(results, r => r.CanOpen).Reason);
        Assert.Contains("fixture-rules/v1: Detected", Assert.Single(results, r => !r.CanOpen).Reason);
        Assert.True(repo.VerifyAudit().Valid);
    }

    [Fact]
    public async Task RequiredSecondEngineCanBlockAnApprovedFixtureAndBothResultsAreAudited()
    {
        using var repo = new DemoRepository(root, Path.Combine(root, "test.db"));
        var second = new TestEngine(input =>
        {
            Assert.Equal(input.Sha256, DemoFixtureManifest.Hash(input.Bytes.Span));
            return ScanStatus.Unavailable;
        });
        var import = new DemoImport(repo, (_, _, _) => throw new InvalidOperationException("Worker ran."),
            new FixtureScanEngine(), second);

        var run = await import.RunAsync([DemoFixtureId.GoldCircle], CancellationToken.None);
        var result = Assert.Single(repo.Reload(run.Id).Results);
        Assert.False(result.CanOpen);
        Assert.Contains("fixture-rules/v1: NoDetection", result.Reason);
        Assert.Contains("test/v1: Unavailable", result.Reason);
        Assert.True(repo.VerifyAudit().Valid);
    }

    [Fact]
    public async Task FixtureRulesRejectChangedBytesWithOriginalHash()
    {
        var fixture = DemoFixtures.Get(DemoFixtureId.GoldCircle);
        byte[] bytes = await DemoFixtures.ReadAsync(fixture, CancellationToken.None);
        bytes[^1] ^= 1;
        var outcome = await new FixtureScanEngine().ScanAsync(new(fixture.Id, fixture.InputHash, bytes), CancellationToken.None);
        Assert.Equal(ScanStatus.Detected, outcome.Status);
    }

    [Fact]
    public async Task CallerCancellationDuringScanLeavesNoResult()
    {
        using var repo = new DemoRepository(root, Path.Combine(root, "test.db"));
        using var stop = new CancellationTokenSource();
        var engine = new TestEngine(_ =>
        {
            stop.Cancel();
            return ScanStatus.NoDetection;
        });
        var import = new DemoImport(repo, (_, _, _) => throw new InvalidOperationException("Worker ran."), engine);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => import.RunAsync([DemoFixtureId.GoldCircle], stop.Token));
        Assert.Null(repo.Latest());
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(root, "staging")));
    }

    sealed class TestEngine(Func<ScanInput, ScanStatus> result) : IScanEngine
    {
        public string Name => "test/v1";

        public Task<ScanOutcome> ScanAsync(ScanInput input, CancellationToken cancel) => Task.FromResult(new ScanOutcome(result(input)));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
