using UsbGuard.Core.Helper;
using Xunit;

namespace UsbGuard.Tests;

public class HelperAuthorizationTests
{
    const string AdminSid = "S-1-5-21-100-200-300-1001";
    const string OtherSid = "S-1-5-21-100-200-300-1002";
    const string Target = @"USB\VID_1234&PID_5678\DEMO";
    const string SecondTarget = @"USB\VID_1234&PID_5678\DEMO2";
    const string Keyboard = @"USB\VID_1234&PID_0001\KEYBOARD";
    readonly HelperScope scope = new(HelperOperation.Apply, Target, "policy-v1");
    readonly HelperElevatedContext caller = new(AdminSid, AdminSid, true, Guid.NewGuid());
    readonly HelperBaseline baseline = new("policy-v1", [Target, SecondTarget, Keyboard], [Keyboard]);
    readonly ManualClock clock = new();
    readonly HelperAuthorization gate;

    public HelperAuthorizationTests() => gate = new HelperAuthorization(clock);

    [Theory]
    [InlineData((int)HelperOperation.Apply)]
    [InlineData((int)HelperOperation.Verify)]
    [InlineData((int)HelperOperation.Rollback)]
    [InlineData((int)HelperOperation.DryRun)]
    public void EachFixedOperationNeedsBoundConsent(int operation)
    {
        var request = scope with { Operation = (HelperOperation)operation };
        if (request.Operation is HelperOperation.Verify or HelperOperation.Rollback)
            request = request with { TransactionId = Guid.NewGuid() };
        Guid nonce = Start(request);
        Assert.Equal(HelperDecision.Authorized, gate.Authorize(request, caller, baseline, nonce,
            Evidence(nonce, HelperFactor.WindowsHello), Evidence(nonce, HelperFactor.ApplicationPassword)));
        Assert.Equal(HelperDecision.MissingChallenge, gate.Authorize(request, caller, baseline, nonce,
            Evidence(nonce, HelperFactor.WindowsHello), Evidence(nonce, HelperFactor.ApplicationPassword)));
    }

    [Fact]
    public void DirectCallsAndMalformedScopesFailClosed()
    {
        Guid random = Guid.NewGuid();
        Assert.Equal(HelperDecision.MissingChallenge, gate.Authorize(scope, caller, baseline, random,
            Evidence(random, HelperFactor.WindowsHello), Evidence(random, HelperFactor.ApplicationPassword)));
        Assert.Equal(HelperDecision.InvalidRequest, gate.Begin(scope with { Operation = (HelperOperation)501 }, caller, baseline).Decision);
        Assert.Equal(HelperDecision.InvalidRequest, gate.Begin(scope with { Target = "" }, caller, baseline).Decision);
        Assert.Equal(HelperDecision.InvalidRequest, gate.Begin(scope with { Target = Target + '\n' }, caller, baseline).Decision);
        Assert.Equal(HelperDecision.InvalidRequest, gate.Begin(scope with { BaselineVersion = null }, caller, baseline).Decision);
    }

    [Fact]
    public void TokenSidAndElevatedSessionMustBeTrustedAndSameAccount()
    {
        Assert.Equal(HelperDecision.MissingAdministratorToken, gate.Begin(scope,
            caller with { AdministratorToken = false }, baseline).Decision);
        Assert.Equal(HelperDecision.InvalidPrincipal, gate.Begin(scope,
            caller with { ElevatedSession = Guid.Empty }, baseline).Decision);
        Assert.Equal(HelperDecision.InvalidPrincipal, gate.Begin(scope,
            caller with { InitiatorSid = "BOGUS", ElevatedSid = "BOGUS" }, baseline).Decision);
        Assert.Equal(HelperDecision.CrossAccountElevationDisabled, gate.Begin(scope,
            caller with { ElevatedSid = OtherSid }, baseline).Decision);

        Guid nonce = Start();
        Assert.Equal(HelperDecision.CrossAccountElevationDisabled, gate.Authorize(scope,
            caller with { ElevatedSid = OtherSid }, baseline, nonce,
            Evidence(nonce, HelperFactor.WindowsHello), Evidence(nonce, HelperFactor.ApplicationPassword)));
        Assert.Equal(HelperDecision.ChallengeBindingMismatch, gate.Authorize(scope,
            caller with { ElevatedSession = Guid.NewGuid() }, baseline, nonce,
            Evidence(nonce, HelperFactor.WindowsHello), Evidence(nonce, HelperFactor.ApplicationPassword)));
        Assert.Equal(HelperDecision.ChallengeBindingMismatch, gate.Authorize(scope,
            caller with { InitiatorSid = OtherSid, ElevatedSid = OtherSid }, baseline, nonce,
            Evidence(nonce, HelperFactor.WindowsHello), Evidence(nonce, HelperFactor.ApplicationPassword)));
        Assert.Equal(HelperDecision.Authorized, Authorize(nonce));
    }

    [Fact]
    public void MatchingFactorEvidenceCannotSupplyAMissingTrustedPrincipal()
    {
        Assert.Equal(HelperDecision.MissingAdministratorToken, gate.Begin(scope, null, baseline).Decision);
        Guid nonce = Start();
        var hello = Evidence(nonce, HelperFactor.WindowsHello);
        var password = Evidence(nonce, HelperFactor.ApplicationPassword);

        Assert.Equal(HelperDecision.MissingAdministratorToken,
            gate.Authorize(scope, null, baseline, nonce, hello, password));
        Assert.Equal(HelperDecision.Authorized, gate.Authorize(scope, caller, baseline, nonce, hello, password));
    }

    [Fact]
    public void LosingTheAdministratorTokenRevokesConsent()
    {
        Guid nonce = Start();
        Assert.Equal(HelperDecision.MissingAdministratorToken, gate.Authorize(scope,
            caller with { AdministratorToken = false }, baseline, nonce,
            Evidence(nonce, HelperFactor.WindowsHello), Evidence(nonce, HelperFactor.ApplicationPassword)));
        Assert.Equal(HelperDecision.MissingChallenge, Authorize(nonce));
    }

    [Fact]
    public void ProtectedAndUnknownTargetsCannotStartAChallenge()
    {
        Assert.Equal(HelperDecision.ProtectedTarget, gate.Begin(scope with { Target = Keyboard }, caller, baseline).Decision);
        Assert.Equal(HelperDecision.TargetNotInBaseline, gate.Begin(scope with { Target = SecondTarget + "-other" },
            caller, baseline).Decision);
        var protectedAgain = new HelperBaseline("policy-v1", [Target], [Target]);
        Guid nonce = Start();
        Assert.Equal(HelperDecision.ProtectedTarget, gate.Authorize(scope, caller, protectedAgain, nonce,
            Evidence(nonce, HelperFactor.WindowsHello), Evidence(nonce, HelperFactor.ApplicationPassword)));
        Assert.Equal(HelperDecision.MissingChallenge, Authorize(nonce));
    }

    [Fact]
    public void RequestScopeCannotBeChangedAfterConsent()
    {
        Guid changedOperation = Start();
        Assert.Equal(HelperDecision.ChallengeBindingMismatch, Authorize(changedOperation, scope with
        {
            Operation = HelperOperation.Rollback, TransactionId = Guid.NewGuid()
        }));
        Guid changedTarget = Start();
        Assert.Equal(HelperDecision.ChallengeBindingMismatch, Authorize(changedTarget, scope with { Target = SecondTarget }));
        Assert.Equal(HelperDecision.MissingChallenge, Authorize(changedTarget));

        Guid casingOnly = Start();
        Assert.Equal(HelperDecision.Authorized, Authorize(casingOnly, scope with { Target = Target.ToLowerInvariant() }));

        var rollback = scope with { Operation = HelperOperation.Rollback, TransactionId = Guid.NewGuid() };
        Assert.Equal(HelperDecision.InvalidRequest, gate.Begin(rollback with { TransactionId = null }, caller, baseline).Decision);
        Guid differentTransaction = Start(rollback);
        Assert.Equal(HelperDecision.ChallengeBindingMismatch, Authorize(differentTransaction, rollback with { TransactionId = Guid.NewGuid() }));
    }

    [Fact]
    public void AChangedBaselineCannotReuseConsent()
    {
        Guid nonce = Start();
        var changed = new HelperBaseline("policy-v2", [Target], []);
        Assert.Equal(HelperDecision.BaselineChanged, gate.Authorize(scope with { BaselineVersion = "policy-v2" },
            caller, changed, nonce, Evidence(nonce, HelperFactor.WindowsHello), Evidence(nonce, HelperFactor.ApplicationPassword)));
        Assert.Equal(HelperDecision.MissingChallenge, Authorize(nonce));

        nonce = Start();
        var editedWithoutNewVersion = new HelperBaseline("policy-v1", [Target], []);
        Assert.Equal(HelperDecision.BaselineChanged, gate.Authorize(scope, caller, editedWithoutNewVersion, nonce,
            Evidence(nonce, HelperFactor.WindowsHello), Evidence(nonce, HelperFactor.ApplicationPassword)));
    }

    [Theory]
    [InlineData("missing", false)]
    [InlineData("factor", false)]
    [InlineData("sid", false)]
    [InlineData("nonce", false)]
    [InlineData("session", false)]
    [InlineData("unverified", false)]
    [InlineData("missing", true)]
    [InlineData("factor", true)]
    [InlineData("sid", true)]
    [InlineData("nonce", true)]
    [InlineData("session", true)]
    [InlineData("unverified", true)]
    public void EachElevatedFactorMustBeVerifiedAndBound(string fault, bool rejectHello)
    {
        Guid nonce = Start();
        var hello = Evidence(nonce, HelperFactor.WindowsHello);
        var password = Evidence(nonce, HelperFactor.ApplicationPassword);
        var original = rejectHello ? hello : password;
        HelperFactorEvidence? invalid = fault switch
        {
            "missing" => null,
            "factor" => rejectHello ? password : hello,
            "sid" => original with { Sid = OtherSid },
            "nonce" => original with { Nonce = Guid.NewGuid() },
            "session" => original with { ElevatedSession = Guid.NewGuid() },
            _ => original with { Verified = false }
        };
        Assert.Equal(HelperDecision.ConsentMismatch, gate.Authorize(scope, caller, baseline, nonce,
            rejectHello ? invalid : hello, rejectHello ? password : invalid));
        Assert.Equal(HelperDecision.MissingChallenge, Authorize(nonce));
    }

    [Fact]
    public void ChallengeExpiresAtTheMonotonicDeadline()
    {
        Guid expired = Start();
        clock.Advance(HelperAuthorization.ChallengeLifetime);
        Assert.Equal(HelperDecision.ExpiredChallenge, Authorize(expired));
        Guid valid = Start();
        clock.Advance(HelperAuthorization.ChallengeLifetime - TimeSpan.FromTicks(1));
        Assert.Equal(HelperDecision.Authorized, Authorize(valid));
    }

    [Fact]
    public async Task ConcurrentRetriesAuthorizeAtMostOnce()
    {
        Guid nonce = Start();
        var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => Authorize(nonce))));
        Assert.Single(results, result => result == HelperDecision.Authorized);
        Assert.Equal(15, results.Count(result => result == HelperDecision.MissingChallenge));
    }

    Guid Start(HelperScope? request = null)
    {
        var issued = gate.Begin(request ?? scope, caller, baseline);
        Assert.Equal(HelperDecision.ChallengeIssued, issued.Decision);
        return Assert.IsType<Guid>(issued.Nonce);
    }

    HelperDecision Authorize(Guid nonce, HelperScope? request = null) =>
        gate.Authorize(request ?? scope, caller, baseline, nonce, Evidence(nonce, HelperFactor.WindowsHello),
            Evidence(nonce, HelperFactor.ApplicationPassword));

    HelperFactorEvidence Evidence(Guid nonce, HelperFactor factor) =>
        new(factor, true, AdminSid, caller.ElevatedSession, nonce);

    sealed class ManualClock : TimeProvider
    {
        long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref timestamp);
        public void Advance(TimeSpan elapsed) => Interlocked.Add(ref timestamp, elapsed.Ticks);
    }
}
