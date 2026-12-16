using System.Buffers.Binary;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using UsbGuard.Core.Helper;
using Xunit;

namespace UsbGuard.Tests;

public class HelperPipeTests
{
    const string Target = @"USB\VID_1234&PID_5678\FAKE";
    const string OtherTarget = @"USB\VID_1234&PID_5678\OTHER";
    const string Sid = "S-1-5-21-10-20-30-1001";
    const string Version = "fake-policy-v1";
    static readonly HelperScope Apply = new(HelperOperation.Apply, Target, Version);
    static readonly HelperPolicyPlan Plan = new(Target, Version, [new("access", new("enabled"))]);

    sealed class WindowsTheoryAttribute : TheoryAttribute
    {
        public WindowsTheoryAttribute()
        {
            if (!OperatingSystem.IsWindows()) Skip = "Requires a Windows pipe client token.";
        }
    }

    // Both endpoints run as the same local user. Elevation and both factors remain simulated.
    [WindowsTheory, SupportedOSPlatform("windows")]
    [InlineData(TokenImpersonationLevel.Identification, true, true)]
    [InlineData(TokenImpersonationLevel.Identification, false, false)]
    [InlineData(TokenImpersonationLevel.Anonymous, true, false)]
    public async Task WindowsPipeRequiresTheExpectedPeerBeforeConsent(TokenImpersonationLevel level,
        bool matchingSid, bool accepted)
    {
        using var user = WindowsIdentity.GetCurrent();
        var fixture = new Fixture(matchingSid ? user.User!.Value : "S-1-0-0", level);
        var result = await fixture.RequestAsync(Apply, fixture.Issue(Apply));

        Assert.Equal(accepted ? HelperDecision.Authorized : HelperDecision.InvalidPrincipal, result.Authorization);
        Assert.Equal(accepted ? HelperRunStatus.Applied : HelperRunStatus.Denied, result.Status);
        Assert.Equal(accepted ? 1 : 0, fixture.ConsentCalls);
        Assert.Equal(accepted ? 1 : 0, fixture.Policy.Writes);
    }

    [Fact]
    public async Task AuthorizedApplyVerifyAndRollbackUseServerConsent()
    {
        var fixture = new Fixture();
        var apply = await fixture.RequestAsync(Apply, fixture.Issue(Apply));
        Assert.Equal(HelperRunStatus.Applied, apply.Status);
        Guid transactionId = Assert.IsType<Guid>(apply.TransactionId);
        Assert.Equal(new HelperPolicyValue("enabled"), fixture.Policy.Value);
        Assert.Equal(1, fixture.Policy.Writes);

        var verify = new HelperScope(HelperOperation.Verify, Target, Version, transactionId);
        Assert.Equal(HelperRunStatus.Verified, (await fixture.RequestAsync(verify, fixture.Issue(verify))).Status);
        Assert.Equal(1, fixture.Policy.Writes);

        var rollback = verify with { Operation = HelperOperation.Rollback };
        Assert.Equal(HelperRunStatus.RolledBack, (await fixture.RequestAsync(rollback, fixture.Issue(rollback))).Status);
        Assert.Equal(HelperPolicyValue.Absent, fixture.Policy.Value);
        Assert.Equal(2, fixture.Policy.Writes);
    }

    [Fact]
    public async Task ReplayingTheSameFrameOnAnotherConnectionCannotWriteTwice()
    {
        var fixture = new Fixture();
        byte[] frame = Frame(Request(Apply, fixture.Issue(Apply)));

        Assert.Equal(HelperRunStatus.Applied, (await fixture.SendAsync(frame)).Status);
        Assert.Equal(HelperDecision.MissingChallenge, (await fixture.SendAsync(frame)).Authorization);
        Assert.Equal(1, fixture.Policy.Writes);
    }

    [Fact]
    public async Task ValidScopeAndNonceCannotReplaceServerConsent()
    {
        var fixture = new Fixture();
        Guid nonce = fixture.Issue(Apply, approved: false);

        Assert.Equal(HelperDecision.ConsentMismatch, (await fixture.RequestAsync(Apply, nonce)).Authorization);
        Assert.Equal(HelperDecision.MissingChallenge, (await fixture.RequestAsync(Apply, nonce)).Authorization);
        Assert.Equal(0, fixture.Policy.Writes);
    }

    [Theory]
    [InlineData(false, (int)HelperDecision.MissingAdministratorToken)]
    [InlineData(true, (int)HelperDecision.ChallengeBindingMismatch)]
    public async Task NonceAndScopeCannotReplaceTheServerPrincipal(bool administrator, int decision)
    {
        var fixture = new Fixture();
        Guid nonce = fixture.Issue(Apply);
        const string otherSid = "S-1-5-21-10-20-30-1002";
        var other = new HelperElevatedContext(otherSid, otherSid, administrator, Guid.NewGuid());

        Assert.Equal((HelperDecision)decision, (await fixture.SendAsync(Frame(Request(Apply, nonce)), other)).Authorization);
        Assert.Equal(0, fixture.Policy.Writes);
    }

    [Theory]
    [InlineData("administratorToken", "true")]
    [InlineData("initiatorSid", "\"S-1-5-21-10-20-30-1001\"")]
    [InlineData("elevatedSid", "\"S-1-5-21-10-20-30-1001\"")]
    [InlineData("elevatedSession", "\"8ed630cc-5e0c-422d-96e7-3bbf45825459\"")]
    [InlineData("windowsHello", "true")]
    [InlineData("applicationPassword", "true")]
    public async Task ClientAuthorityClaimsAreRejected(string field, string value)
    {
        var fixture = new Fixture();
        string valid = Request(Apply, fixture.Issue(Apply));
        string claimed = valid[..^1] + $",\"{field}\":{value}}}";

        Assert.Equal(HelperDecision.InvalidRequest, (await fixture.SendAsync(Frame(claimed))).Authorization);
        Assert.Equal(0, fixture.Policy.Writes);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"operation\":\"Apply\",\"target\":42}")]
    public async Task InvalidRequestsAreRejected(string json)
    {
        var fixture = new Fixture();

        Assert.Equal(HelperDecision.InvalidRequest, (await fixture.SendAsync(Frame(json))).Authorization);
        Assert.Equal(0, fixture.Policy.Writes);
    }

    [Theory]
    [InlineData(false, (int)HelperDecision.ChallengeBindingMismatch)]
    [InlineData(true, (int)HelperDecision.BaselineChanged)]
    public async Task ChangedScopeCannotReuseConsent(bool changeBaseline, int decision)
    {
        var fixture = new Fixture();
        Guid nonce = fixture.Issue(Apply);
        var changed = changeBaseline ? Apply with { BaselineVersion = "fake-policy-v2" } : Apply with { Target = OtherTarget };

        Assert.Equal((HelperDecision)decision, (await fixture.RequestAsync(changed, nonce)).Authorization);
        Assert.Equal(0, fixture.Policy.Writes);
    }

    [Fact]
    public async Task MalformedJsonStringIsRejected()
    {
        var fixture = new Fixture();
        string request = Request(Apply, fixture.Issue(Apply)).Replace(Version, "\\uD800", StringComparison.Ordinal);

        Assert.Equal(HelperDecision.InvalidRequest, (await fixture.SendAsync(Frame(request))).Authorization);
        Assert.Equal(0, fixture.Policy.Writes);
    }

    [Theory]
    [InlineData("\"DryRun\"")]
    [InlineData("\"Read\"")]
    [InlineData("1")]
    [InlineData("null")]
    public async Task OperationsRequireTheExactWhitelistedName(string operation)
    {
        var fixture = new Fixture();
        string request = Request(Apply, fixture.Issue(Apply)).Replace("\"Apply\"", operation, StringComparison.Ordinal);

        Assert.Equal(HelperDecision.InvalidRequest, (await fixture.SendAsync(Frame(request))).Authorization);
        Assert.Equal(0, fixture.Policy.Writes);
    }

    [Fact]
    public async Task DuplicateScopeFieldIsRejected()
    {
        var fixture = new Fixture();
        string valid = Request(Apply, fixture.Issue(Apply));

        Assert.Equal(HelperDecision.InvalidRequest,
            (await fixture.SendAsync(Frame(valid[..^1] + ",\"operation\":\"Apply\"}"))).Authorization);
        Assert.Equal(0, fixture.Policy.Writes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(HelperPipeHost.MaxRequestBytes + 1)]
    [InlineData(int.MaxValue)]
    public async Task InvalidFrameLengthIsRejectedWithoutReadingABody(int length)
    {
        var fixture = new Fixture();
        var header = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(header, length);

        Assert.Equal(HelperDecision.InvalidRequest, (await fixture.SendAsync(header)).Authorization);
        Assert.Equal(0, fixture.Policy.Writes);
    }

    [Fact]
    public async Task FrameAtQuotaIsAccepted()
    {
        var fixture = new Fixture();
        string request = Request(Apply, fixture.Issue(Apply)).PadRight(HelperPipeHost.MaxRequestBytes, ' ');

        Assert.Equal(HelperRunStatus.Applied, (await fixture.SendAsync(Frame(request))).Status);
        Assert.Equal(1, fixture.Policy.Writes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(sizeof(int))]
    [InlineData(sizeof(int) + 1)]
    public async Task DisconnectBeforeCompleteFrameCannotDispatch(int bytesSent)
    {
        var fixture = new Fixture();
        byte[] frame = Frame(Request(Apply, fixture.Issue(Apply)));

        await fixture.DisconnectAsync(frame[..bytesSent]);

        Assert.Equal(0, fixture.Policy.Writes);
        Assert.Equal(HelperRunStatus.Applied, (await fixture.SendAsync(frame)).Status);
        Assert.Equal(1, fixture.Policy.Writes);
    }

    static string Request(HelperScope scope, Guid nonce) => JsonSerializer.Serialize(new
    {
        operation = scope.Operation.ToString(),
        target = scope.Target,
        baselineVersion = scope.BaselineVersion,
        transactionId = scope.TransactionId,
        nonce
    });

    static byte[] Frame(string json)
    {
        byte[] body = Encoding.UTF8.GetBytes(json);
        byte[] frame = new byte[body.Length + sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(frame, body.Length);
        body.CopyTo(frame.AsSpan(sizeof(int)));
        return frame;
    }

    sealed class Fixture
    {
        readonly string name = "UsbGuard.Tests.Helper." + Guid.NewGuid().ToString("N");
        readonly HelperBaseline baseline = new(Version, [Target, OtherTarget], [], [Plan]);
        readonly HelperElevatedContext principal;
        readonly TokenImpersonationLevel peerLevel;
        readonly bool verifyWindowsPeer;
        readonly HelperAuthorization authorization = new(TimeProvider.System);
        readonly HelperTransactions transactions;
        readonly HashSet<Guid> approvedNonces = [];

        internal PolicyBackend Policy { get; } = new();

        internal int ConsentCalls { get; private set; }

        internal Fixture(string? expectedWindowsSid = null, TokenImpersonationLevel level = TokenImpersonationLevel.None)
        {
            verifyWindowsPeer = expectedWindowsSid is not null;
            string sid = expectedWindowsSid ?? Sid;
            principal = new(sid, sid, true, Guid.NewGuid());
            peerLevel = level;
            transactions = new(authorization, Policy, new Journal());
        }

        internal Guid Issue(HelperScope scope, bool approved = true)
        {
            var issue = authorization.Begin(scope, principal, baseline);
            Assert.Equal(HelperDecision.ChallengeIssued, issue.Decision);
            Guid nonce = Assert.IsType<Guid>(issue.Nonce);
            if (approved) approvedNonces.Add(nonce);
            return nonce;
        }

        (HelperFactorEvidence?, HelperFactorEvidence?) Consent(Guid nonce)
        {
            if (verifyWindowsPeer && OperatingSystem.IsWindows())
            {
                using var impersonation = WindowsIdentity.GetCurrent(ifImpersonating: true);
                Assert.Null(impersonation);
            }
            ConsentCalls++;
            return approvedNonces.Contains(nonce)
                ? (new(HelperFactor.WindowsHello, true, principal.ElevatedSid, principal.ElevatedSession, nonce),
                    new(HelperFactor.ApplicationPassword, true, principal.ElevatedSid, principal.ElevatedSession, nonce))
                : (null, null);
        }

        internal Task<HelperRunResult> RequestAsync(HelperScope scope, Guid nonce) => SendAsync(Frame(Request(scope, nonce)));

        internal async Task<HelperRunResult> SendAsync(byte[] frame, HelperElevatedContext? connectionPrincipal = null) =>
            Assert.IsType<HelperRunResult>(await ExchangeAsync(frame, disconnect: false, connectionPrincipal));

        internal Task DisconnectAsync(byte[] partialFrame) => ExchangeAsync(partialFrame, disconnect: true);

        async Task<HelperRunResult?> ExchangeAsync(byte[] frame, bool disconnect,
            HelperElevatedContext? connectionPrincipal = null)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var host = new HelperPipeHost(transactions, baseline, connectionPrincipal ?? principal, Consent, verifyWindowsPeer);
            var serving = host.ServeOneAsync(name, deadline.Token);
            try
            {
                using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, peerLevel);
                await client.ConnectAsync(deadline.Token);
                await client.WriteAsync(frame, deadline.Token);
                return disconnect ? null : await JsonSerializer.DeserializeAsync<HelperRunResult>(client,
                    cancellationToken: deadline.Token);
            }
            finally
            {
                await serving;
            }
        }
    }

    sealed class PolicyBackend : IHelperPolicyBackend
    {
        HelperBackendEntry entry = new(HelperPolicyValue.Absent, 0, null);

        internal HelperPolicyValue Value => entry.Value;
        internal int Writes { get; private set; }

        public HelperBackendEntry Read(HelperPolicyAddress address)
        {
            Assert.Equal(new HelperPolicyAddress(Target, "access"), address);
            return entry;
        }

        public bool TryWrite(HelperPolicyAddress address, HelperBackendEntry expected, HelperPolicyValue value, Guid receipt,
            out HelperBackendEntry? written)
        {
            written = null;
            if (Read(address) != expected) return false;
            written = entry = new(value, entry.Revision + 1, receipt);
            Writes++;
            return true;
        }
    }

    sealed class Journal : IHelperJournalStore
    {
        readonly Dictionary<Guid, HelperJournalEntry> entries = [];
        public HelperJournalEntry? Load(Guid id) => entries.GetValueOrDefault(id);
        public void Save(HelperJournalEntry entry) => entries[entry.Id] = entry;
    }
}
