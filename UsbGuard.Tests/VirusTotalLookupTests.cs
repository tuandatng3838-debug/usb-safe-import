using System.Net;
using System.Text.Json;
using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public sealed class VirusTotalLookupTests : IDisposable
{
    const string Key = "test-api-key";
    static readonly string Hash = DemoFixtureManifest.Get(DemoFixtureId.GoldCircle).InputHash;
    readonly string root = Path.Combine(Path.GetTempPath(), "UsbGuard-virus-total-" + Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData(null)]
    [InlineData("off")]
    public async Task SavedKeyDoesNotEnableRequests(string? setting)
    {
        using var http = new HttpClient(new Handler(_ => throw new InvalidOperationException("An HTTP request was sent.")));
        using var repo = Open();
        var lookup = VirusTotalLookup.FromSettings(setting, Key, http);
        Assert.Null(lookup);
        var import = new DemoImport(repo, Decode, lookup, new FixtureScanEngine());
        var run = await import.RunAsync([DemoFixtureId.GoldCircle], CancellationToken.None);
        Assert.True(Assert.Single(run.Results).CanOpen);
    }

    [Theory]
    [InlineData(0, 0, ScanStatus.NoDetection, true)]
    [InlineData(1, 0, ScanStatus.Detected, false)]
    [InlineData(0, 1, ScanStatus.Detected, false)]
    public async Task EnabledLookupSendsOnlyHashAndRecordsOutcome(int malicious, int suspicious, ScanStatus status, bool canOpen)
    {
        using var http = new HttpClient(new Handler(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal($"https://www.virustotal.com/api/v3/files/{Hash.ToLowerInvariant()}", request.RequestUri!.AbsoluteUri);
            Assert.Equal(Key, Assert.Single(request.Headers.GetValues("x-apikey")));
            Assert.Null(request.Content);
            return Reply(HttpStatusCode.OK, Report(Hash, malicious, suspicious));
        }));
        using var repo = Open();
        var lookup = VirusTotalLookup.FromSettings("on", Key, http);
        var import = new DemoImport(repo, canOpen ? Decode : (_, _, _) => throw new InvalidOperationException("Worker ran."),
            lookup, new FixtureScanEngine());

        var run = await import.RunAsync([DemoFixtureId.GoldCircle], CancellationToken.None);
        var persisted = Assert.Single(repo.Reload(run.Id).Results);
        Assert.Equal(canOpen, persisted.CanOpen);
        Assert.Contains($"virustotal/v1: {status}", persisted.Reason);
        Assert.DoesNotContain(Key, persisted.Reason);
        Assert.True(repo.VerifyAudit().Valid);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, ScanStatus.Unavailable)]
    [InlineData(HttpStatusCode.Unauthorized, ScanStatus.Unavailable)]
    [InlineData(HttpStatusCode.TooManyRequests, ScanStatus.Unavailable)]
    [InlineData(HttpStatusCode.Redirect, ScanStatus.Error)]
    [InlineData(HttpStatusCode.BadGateway, ScanStatus.Error)]
    public async Task ServiceFailureIsAuditedWithoutOverridingRequiredApproval(HttpStatusCode httpStatus, ScanStatus expected)
    {
        using var http = new HttpClient(new Handler(_ => Reply(httpStatus, Key)));
        using var repo = Open();
        var lookup = VirusTotalLookup.FromSettings("on", Key, http);
        var import = new DemoImport(repo, Decode, lookup, new FixtureScanEngine());

        var run = await import.RunAsync([DemoFixtureId.GoldCircle], CancellationToken.None);
        var persisted = Assert.Single(repo.Reload(run.Id).Results);
        Assert.True(persisted.CanOpen);
        Assert.Contains($"virustotal/v1: {expected}", persisted.Reason);
        Assert.DoesNotContain(Key, persisted.Reason);
        Assert.True(repo.VerifyAudit().Valid);
    }

    [Fact]
    public async Task DifferentHashCannotSupplyAReportForThisFile()
    {
        string otherHash = DemoFixtureManifest.Get(DemoFixtureId.GreenSquare).InputHash;
        using var http = new HttpClient(new Handler(_ => Reply(HttpStatusCode.OK, Report(otherHash, 1, 0))));
        var lookup = VirusTotalLookup.FromSettings("on", Key, http)!;
        Assert.Equal(ScanStatus.Unavailable, (await lookup.LookupAsync(Hash, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task EmptyAnalysisIsNotANegativeVerdict()
    {
        using var http = new HttpClient(new Handler(_ => Reply(HttpStatusCode.OK, Report(Hash, 0, 0, 0))));
        var lookup = VirusTotalLookup.FromSettings("on", Key, http)!;
        Assert.Equal(ScanStatus.Unavailable, (await lookup.LookupAsync(Hash, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task MissingKeyPreventsNetworkRequestAndIsRecorded()
    {
        using var http = new HttpClient(new Handler(_ => throw new InvalidOperationException("An HTTP request was sent.")));
        var lookup = VirusTotalLookup.FromSettings("on", null, http)!;
        Assert.Equal(ScanStatus.Unavailable, (await lookup.LookupAsync(Hash, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task TransportCancellationWithoutCallerCancellationIsATimeout()
    {
        using var http = new HttpClient(new Handler(_ => throw new OperationCanceledException()));
        var lookup = VirusTotalLookup.FromSettings("on", Key, http)!;
        Assert.Equal(ScanStatus.TimedOut, (await lookup.LookupAsync(Hash, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task RequiredRejectionSkipsLookup()
    {
        using var http = new HttpClient(new Handler(_ => throw new InvalidOperationException("An HTTP request was sent.")));
        using var repo = Open();
        var lookup = VirusTotalLookup.FromSettings("on", Key, http);
        var import = new DemoImport(repo, (_, _, _) => throw new InvalidOperationException("Worker ran."),
            lookup, new FixtureScanEngine());
        var run = await import.RunAsync([DemoFixtureId.TextFake], CancellationToken.None);
        Assert.False(Assert.Single(run.Results).CanOpen);
    }

    DemoRepository Open() => new(root, Path.Combine(root, "test.db"));

    static Task<byte[]> Decode(DemoFixture fixture, byte[] bytes, CancellationToken cancel) =>
        Task.FromResult(DemoFixtureTests.InflatePixels(bytes));

    static HttpResponseMessage Reply(HttpStatusCode status, string content) => new(status) { Content = new StringContent(content) };

    static string Report(string hash, int malicious, int suspicious, int undetected = 10) => JsonSerializer.Serialize(new
    {
        data = new { type = "file", id = hash, attributes = new { last_analysis_stats = new { malicious, suspicious, undetected, harmless = 0 } } }
    });

    sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
            Task.FromResult(reply(request));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
