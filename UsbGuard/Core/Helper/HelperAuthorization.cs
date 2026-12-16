using System.Collections.Frozen;
using System.Globalization;

namespace UsbGuard.Core.Helper;

internal enum HelperOperation { Apply = 1, Verify, Rollback, DryRun }
internal enum HelperFactor { WindowsHello, ApplicationPassword }

internal enum HelperDecision
{
    InvalidRequest,
    MissingAdministratorToken,
    InvalidPrincipal,
    CrossAccountElevationDisabled,
    BaselineChanged,
    ProtectedTarget,
    TargetNotInBaseline,
    ChallengeIssued,
    TooManyPendingChallenges,
    MissingChallenge,
    ExpiredChallenge,
    ChallengeBindingMismatch,
    ConsentMismatch,
    Authorized
}

// The incoming operation describes scope only. Identity and factor evidence must come
// from the trusted elevated process, never from fields supplied over IPC by its caller.
internal sealed record HelperScope(HelperOperation Operation, string? Target, string? BaselineVersion, Guid? TransactionId = null);
internal sealed record HelperElevatedContext(string InitiatorSid, string ElevatedSid,
    bool AdministratorToken, Guid ElevatedSession);
internal sealed record HelperFactorEvidence(HelperFactor Factor, bool Verified, string Sid,
    Guid ElevatedSession, Guid Nonce);
internal sealed record HelperIssue(HelperDecision Decision, Guid? Nonce = null);

internal sealed class HelperBaseline
{
    readonly FrozenSet<string> allowedTargets;
    readonly FrozenSet<string> protectedTargets;
    readonly FrozenDictionary<string, HelperPolicyPlan> approvedPlans;

    public HelperBaseline(string version, IEnumerable<string> allowed, IEnumerable<string> protectedDevices,
        IEnumerable<HelperPolicyPlan>? plans = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        Version = version;
        allowedTargets = allowed.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        protectedTargets = protectedDevices.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        approvedPlans = (plans ?? []).ToFrozenDictionary(plan => plan.Target, StringComparer.OrdinalIgnoreCase);
    }

    public string Version { get; }

    public bool Contains(string target) => allowedTargets.Contains(target);
    public bool Protects(string target) => protectedTargets.Contains(target);
    public HelperPolicyPlan? PlanFor(string target) => approvedPlans.GetValueOrDefault(target);

    public bool HasSamePolicy(HelperBaseline other) =>
        string.Equals(Version, other.Version, StringComparison.Ordinal) &&
        allowedTargets.SetEquals(other.allowedTargets) && protectedTargets.SetEquals(other.protectedTargets) &&
        approvedPlans.Count == other.approvedPlans.Count && approvedPlans.All(pair =>
            other.approvedPlans.TryGetValue(pair.Key, out var plan) && pair.Value.HasSameChanges(plan));
}

// Policy-only contract. A decision does not inspect a Windows token, prompt for either
// factor, execute an operation, or prove that an operation succeeded.
internal sealed class HelperAuthorization(TimeProvider clock)
{
    const int MaximumPendingChallenges = 32;
    internal static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(2);

    readonly object sync = new();
    readonly Dictionary<Guid, Pending> pending = new();

    sealed record Pending(HelperScope Scope, HelperElevatedContext Principal, HelperBaseline Baseline, long IssuedAt);

    public HelperIssue Begin(HelperScope? request, HelperElevatedContext? principal, HelperBaseline? baseline)
    {
        var denial = PrincipalDenial(principal) ?? ScopeDenial(request, baseline);
        if (denial is HelperDecision rejected) return new(rejected);

        lock (sync)
        {
            long now = clock.GetTimestamp();
            foreach (Guid expired in pending.Where(item => IsExpired(item.Value, now)).Select(item => item.Key).ToArray())
                pending.Remove(expired);
            if (pending.Count >= MaximumPendingChallenges) return new(HelperDecision.TooManyPendingChallenges);

            Guid nonce = Guid.NewGuid();
            pending.Add(nonce, new(request!, principal!, baseline!, now));
            return new(HelperDecision.ChallengeIssued, nonce);
        }
    }

    public HelperDecision Authorize(HelperScope? request, HelperElevatedContext? principal, HelperBaseline? baseline,
        Guid nonce, HelperFactorEvidence? hello, HelperFactorEvidence? password)
    {
        var principalDenial = PrincipalDenial(principal);
        lock (sync)
        {
            if (principalDenial is HelperDecision rejected)
            {
                if (principal is { AdministratorToken: false } && pending.TryGetValue(nonce, out var revoked) &&
                    (principal with { AdministratorToken = true }) == revoked.Principal)
                    pending.Remove(nonce);
                return rejected;
            }
            if (!pending.TryGetValue(nonce, out var challenge)) return HelperDecision.MissingChallenge;
            if (principal != challenge.Principal) return HelperDecision.ChallengeBindingMismatch;

            // A submission from the bound elevated context consumes the challenge,
            // including unsuccessful submissions and downstream operation failures.
            pending.Remove(nonce);
            if (IsExpired(challenge, clock.GetTimestamp())) return HelperDecision.ExpiredChallenge;
            var scopeDenial = ScopeDenial(request, baseline);
            if (scopeDenial is HelperDecision invalidScope) return invalidScope;
            if (!challenge.Baseline.HasSamePolicy(baseline!)) return HelperDecision.BaselineChanged;
            if (request!.Operation != challenge.Scope.Operation || request.TransactionId != challenge.Scope.TransactionId ||
                !string.Equals(request.Target, challenge.Scope.Target, StringComparison.OrdinalIgnoreCase))
                return HelperDecision.ChallengeBindingMismatch;
            if (!Matches(hello, HelperFactor.WindowsHello, challenge.Principal, nonce) ||
                !Matches(password, HelperFactor.ApplicationPassword, challenge.Principal, nonce))
                return HelperDecision.ConsentMismatch;
            return HelperDecision.Authorized;
        }
    }

    bool IsExpired(Pending challenge, long now)
    {
        var elapsed = clock.GetElapsedTime(challenge.IssuedAt, now);
        return elapsed < TimeSpan.Zero || elapsed >= ChallengeLifetime;
    }

    static HelperDecision? PrincipalDenial(HelperElevatedContext? context)
    {
        if (context?.AdministratorToken != true) return HelperDecision.MissingAdministratorToken;
        if (context.ElevatedSession == Guid.Empty || !IsSid(context.InitiatorSid) || !IsSid(context.ElevatedSid))
            return HelperDecision.InvalidPrincipal;
        if (!string.Equals(context.InitiatorSid, context.ElevatedSid, StringComparison.Ordinal))
            return HelperDecision.CrossAccountElevationDisabled;
        return null;
    }

    static bool IsSid(string? sid)
    {
        if (sid is null) return false;
        string[] parts = sid.Split('-');
        return parts.Length is >= 4 and <= 18 && parts[0] == "S" && parts[1] == "1" &&
            ulong.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out ulong authority) &&
            authority <= 0xFFFFFFFFFFFF &&
            parts.Skip(3).All(part => uint.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _));
    }

    static HelperDecision? ScopeDenial(HelperScope? request, HelperBaseline? baseline)
    {
        if (request is null || request.Operation is not (HelperOperation.Apply or HelperOperation.Verify or HelperOperation.Rollback or HelperOperation.DryRun) ||
            request.Target is not { Length: > 0 and < 200 } target || target.Trim() != target ||
            target.Any(char.IsControl) || target.Split('\\') is not [ { Length: > 0 }, { Length: > 0 }, { Length: > 0 } ] ||
            string.IsNullOrWhiteSpace(request.BaselineVersion) ||
            (request.Operation is HelperOperation.Apply or HelperOperation.DryRun ? request.TransactionId is not null :
                request.TransactionId is not Guid id || id == Guid.Empty))
            return HelperDecision.InvalidRequest;
        if (baseline is null || !string.Equals(request.BaselineVersion, baseline.Version, StringComparison.Ordinal))
            return HelperDecision.BaselineChanged;
        if (baseline.Protects(target)) return HelperDecision.ProtectedTarget;
        if (!baseline.Contains(target)) return HelperDecision.TargetNotInBaseline;
        return null;
    }

    static bool Matches(HelperFactorEvidence? evidence, HelperFactor factor, HelperElevatedContext principal, Guid nonce) =>
        evidence is { Verified: true } && evidence.Factor == factor && evidence.ElevatedSession == principal.ElevatedSession &&
        evidence.Nonce == nonce && string.Equals(evidence.Sid, principal.ElevatedSid, StringComparison.Ordinal);
}
