using UsbGuard.Core.Helper;
using Xunit;

namespace UsbGuard.Tests;

public partial class HelperTransactionTests
{
    const string Target = @"USB\VID_1234&PID_5678\FAKE";
    const string Sid = "S-1-5-21-10-20-30-1001";
    const string Version = "fake-policy-v1";
    static readonly HelperPolicyPlan Plan = new(Target, Version,
        [new("access", new("once")), new("state", new("disabled"))]);

    readonly HelperAuthorization gate = new(TimeProvider.System);
    readonly HelperElevatedContext caller = new(Sid, Sid, true, Guid.NewGuid());
    readonly HelperBaseline baseline = new(Version, [Target], [], [Plan]);
    readonly Backend backend = new();
    readonly Journal store = new();
    readonly HelperScope apply = new(HelperOperation.Apply, Target, Version);
    readonly HelperScope dryRun = new(HelperOperation.DryRun, Target, Version);

    HelperTransactions Engine() => new(gate, backend, store);

    [Fact]
    public void DryRunShowsApplyAndReverseRollbackWithoutWriting()
    {
        var extended = Plan with { Changes = Plan.Changes.Add(new("unchanged", new("same"))) };
        var snapshot = new HelperBaseline(Version, [Target], [], [extended]);
        backend.External("state", new("enabled"));
        backend.External("unchanged", new("same"));
        var engine = Engine();
        Guid nonce = Begin(dryRun, snapshot);

        var result = Run(engine, dryRun, nonce, snapshot);

        Assert.Equal(HelperRunStatus.DryRunReady, result.Status);
        Assert.Null(result.TransactionId);
        var preview = Assert.IsType<HelperPolicyPreview>(result.Preview);
        var access = new HelperPolicyAddress(Target, "access");
        var state = new HelperPolicyAddress(Target, "state");
        Assert.Equal(new HelperPreviewStep[]
        {
            new(access, HelperPolicyValue.Absent, new("once")), new(state, new("enabled"), new("disabled"))
        }, preview.Apply);
        Assert.Equal(new HelperPreviewStep[]
        {
            new(state, new("disabled"), new("enabled")), new(access, new("once"), HelperPolicyValue.Absent)
        }, preview.Rollback);
        Assert.Equal(HelperDecision.MissingChallenge, Run(engine, dryRun, nonce, snapshot).Authorization);
        Assert.Equal(new[] { "access", "state", "unchanged" }, backend.Reads);
        Assert.Empty(backend.Writes);
        Assert.Equal(0, store.SaveAttempts);
    }

    [Fact]
    public void DryRunCannotReadAnUnapprovedOrInvalidPlanOrAuthorizeAnApply()
    {
        var engine = Engine();
        const string other = @"USB\VID_1234&PID_5678\OTHER";
        var scoped = new HelperBaseline(Version, [Target, other], [other], [Plan]);
        Assert.Equal(HelperDecision.ProtectedTarget, Run(engine, dryRun with { Target = other },
            Begin(dryRun, scoped), scoped).Authorization);
        Assert.Equal(HelperDecision.TargetNotInBaseline, Run(engine, dryRun with { Target = other },
            Begin(dryRun)).Authorization);
        var invalidPlan = Plan with { Changes = Plan.Changes.Add(new("ACCESS", new("other"))) };
        var invalid = new HelperBaseline(Version, [Target], [], [invalidPlan]);
        Assert.Equal(HelperRunStatus.InvalidPlan, Run(engine, dryRun, Begin(dryRun, invalid), invalid).Status);
        Assert.Equal(HelperDecision.ChallengeBindingMismatch, Run(engine, apply, Begin(dryRun)).Authorization);
        Assert.Empty(backend.Reads);
        Assert.Empty(backend.Writes);
        Assert.Equal(0, store.SaveAttempts);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void FailedPlanningReadCannotPublishAPreviewOrStartApply(int readNumber)
    {
        backend.FailReadNumber = readNumber;
        var preview = Run(Engine(), dryRun, Begin(dryRun));
        Assert.Equal(HelperRunStatus.DryRunIncomplete, preview.Status);
        Assert.Null(preview.Preview);
        Assert.Null(preview.TransactionId);

        backend.FailReadNumber = backend.Reads.Count + readNumber;
        var actual = Run(Engine(), apply, Begin(apply));
        Assert.Equal(HelperRunStatus.ApplyIncomplete, actual.Status);
        Assert.Empty(backend.Writes);
        Assert.Equal(0, store.SaveAttempts);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void FailedReviewReadCanBeRetriedWithFreshConsent(int readNumber)
    {
        var applied = Run(Engine(), apply, Begin(apply));
        var verify = For(HelperOperation.Verify, applied);
        backend.FailReadNumber = backend.Reads.Count + readNumber;
        Assert.Equal(HelperRunStatus.VerificationMismatch, Run(Engine(), verify, Begin(verify)).Status);
        Assert.Equal(HelperRunStatus.Verified, Run(Engine(), verify, Begin(verify)).Status);
        Assert.Equal(2, backend.Writes.Count);

        var rollback = For(HelperOperation.Rollback, applied);
        backend.FailReadNumber = backend.Reads.Count + readNumber;
        Assert.Equal(HelperRunStatus.RollbackIncomplete, Run(Engine(), rollback, Begin(rollback)).Status);
        Assert.Equal(HelperRunStatus.RolledBack, Run(Engine(), rollback, Begin(rollback)).Status);
        Assert.Equal(new[] { "access", "state", "state", "access" }, backend.Writes);
    }

    [Fact]
    public void VerifyDetectsAnAcknowledgedWriteThatDidNotPersist()
    {
        backend.AcknowledgeWithoutPersisting = 2;
        var applied = Run(Engine(), apply, Begin(apply));
        Assert.Equal(HelperRunStatus.Applied, applied.Status);

        var verify = For(HelperOperation.Verify, applied);
        Assert.Equal(HelperRunStatus.VerificationMismatch, Run(Engine(), verify, Begin(verify)).Status);
        Assert.Equal(2, backend.Writes.Count);
    }

    [Fact]
    public async Task ReplayAndUnauthenticatedOperationNeverReachBackend()
    {
        var engine = Engine();
        Assert.Equal(HelperRunStatus.Denied, Run(engine, apply, Guid.NewGuid()).Status);
        Assert.Empty(backend.Writes);
        Guid nonce = Begin(apply);
        var results = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(_ => Task.Run(() => Run(engine, apply, nonce))));
        Assert.Single(results, result => result.Status == HelperRunStatus.Applied);
        Assert.Equal(11, results.Count(result => result.Authorization == HelperDecision.MissingChallenge));
        Assert.Equal(2, backend.Writes.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void PartialApplyRollsBackOnlyWrittenEntriesAndPreservesOriginalAbsence(int writeNumber)
    {
        backend.External("state", new("enabled"));
        backend.FailWriteNumber = writeNumber;
        var engine = Engine();
        Guid nonce = Begin(apply);
        var failed = Run(engine, apply, nonce);
        Assert.Equal(HelperRunStatus.ApplyIncomplete, failed.Status);
        Assert.Equal(HelperDecision.MissingChallenge, Run(engine, apply, nonce).Authorization);
        Assert.Equal(writeNumber == 1 ? HelperPolicyValue.Absent : new HelperPolicyValue("once"), backend.Get("access").Value);
        Assert.Equal(new HelperPolicyValue("enabled"), backend.Get("state").Value);

        var rollback = For(HelperOperation.Rollback, failed);
        Assert.Equal(HelperRunStatus.RolledBack, Run(Engine(), rollback, Begin(rollback)).Status);
        Assert.Equal(HelperPolicyValue.Absent, backend.Get("access").Value);
        Assert.Equal(new HelperPolicyValue("enabled"), backend.Get("state").Value);
        Assert.Equal(writeNumber == 1 ? new[] { "access" } : new[] { "access", "state", "access" }, backend.Writes);
    }

    [Fact]
    public void ResumeCanProveOwnershipAfterWriteBeforeJournalCommit()
    {
        store.FailWhen = entry => entry.Steps.Any(step => step.Progress == HelperStepProgress.Applied);
        var failed = Run(Engine(), apply, Begin(apply));
        Assert.Equal(HelperRunStatus.ApplyIncomplete, failed.Status);
        Guid transaction = Assert.IsType<Guid>(failed.TransactionId);
        Assert.Equal(HelperStepProgress.Applying, store.Load(transaction)!.Steps[0].Progress);
        Assert.Equal(new HelperPolicyValue("once"), backend.Get("access").Value);

        backend.External("state", new("updated-by-mdm"));
        var rollback = For(HelperOperation.Rollback, failed);
        Assert.Equal(HelperRunStatus.RolledBack, Run(Engine(), rollback, Begin(rollback)).Status);
        Assert.Equal(HelperPolicyValue.Absent, backend.Get("access").Value);
        Assert.Equal(new HelperPolicyValue("updated-by-mdm"), backend.Get("state").Value);
    }

    [Fact]
    public void AThirdPartyWriteWithTheSameValueStillCreatesAConflict()
    {
        var result = Run(Engine(), apply, Begin(apply));
        var verification = For(HelperOperation.Verify, result);
        Assert.Equal(HelperRunStatus.Verified, Run(Engine(), verification, Begin(verification)).Status);
        backend.External("access", new("once"));
        Assert.Equal(HelperRunStatus.VerificationMismatch, Run(Engine(), verification, Begin(verification)).Status);

        var rollback = For(HelperOperation.Rollback, result);
        var rolledBack = Run(Engine(), rollback, Begin(rollback));
        Assert.Equal(HelperRunStatus.RollbackIncomplete, rolledBack.Status);
        Assert.Equal(HelperStepProgress.RollbackConflict, store.Load(rollback.TransactionId!.Value)!.Steps[0].Progress);
        Assert.Equal(new HelperPolicyValue("once"), backend.Get("access").Value);
        Assert.Equal(HelperPolicyValue.Absent, backend.Get("state").Value);
    }

    [Fact]
    public void PartialRollbackResumesWithFreshConsentAndDoesNotRepeatRecoveredWrites()
    {
        var applied = Run(Engine(), apply, Begin(apply));
        store.FailWhen = entry => entry.Steps[1].Progress == HelperStepProgress.Restored;
        var rollback = For(HelperOperation.Rollback, applied);
        Guid nonce = Begin(rollback);
        Assert.Equal(HelperRunStatus.RollbackIncomplete, Run(Engine(), rollback, nonce).Status);
        Assert.Equal(HelperDecision.MissingChallenge, Run(Engine(), rollback, nonce).Authorization);
        Assert.Equal(HelperPolicyValue.Absent, backend.Get("state").Value);
        Assert.Equal(new HelperPolicyValue("once"), backend.Get("access").Value);
        Assert.Equal(HelperRunStatus.RolledBack, Run(Engine(), rollback, Begin(rollback)).Status);
        Assert.Equal(new[] { "access", "state", "state", "access" }, backend.Writes);
    }

    [Fact]
    public void JournalFailureBeforeApplyCannotPerformAnyWrite()
    {
        store.FailWhen = _ => true;
        Assert.Equal(HelperRunStatus.ApplyIncomplete, Run(Engine(), apply, Begin(apply)).Status);
        Assert.Empty(backend.Writes);
    }

    [Fact]
    public void APlanForAnotherTargetAndAnUnknownTransactionCannotReachBackend()
    {
        var otherPlan = Plan with { Target = @"USB\VID_1234&PID_5678\OTHER" };
        var unsuitable = new HelperBaseline(Version, [Target], [], [otherPlan]);
        Assert.Equal(HelperRunStatus.InvalidPlan, Run(Engine(), apply, Begin(apply, unsuitable), unsuitable).Status);
        var rollback = new HelperScope(HelperOperation.Rollback, Target, Version, Guid.NewGuid());
        Assert.Equal(HelperRunStatus.UnknownTransaction, Run(Engine(), rollback, Begin(rollback)).Status);
        Assert.Empty(backend.Writes);
    }

    [Fact]
    public void ChangedPlanUnderSameTargetAndVersionCannotUseOldConsent()
    {
        var changed = new HelperBaseline(Version, [Target], [], [Plan with
        {
            Changes = [new("access", new("different")), new("foreign-setting", new("disabled"))]
        }]);
        Guid nonce = Begin(apply);
        Assert.Equal(HelperDecision.BaselineChanged, Run(Engine(), apply, nonce, changed).Authorization);
        Assert.Equal(HelperDecision.MissingChallenge, Run(Engine(), apply, nonce).Authorization);
        Assert.Empty(backend.Writes);
    }

    [Theory]
    [InlineData(1, "state")]
    [InlineData(0, "access")]
    public void FailedRollbackWriteLeavesIntentForRetry(int stepIndex, string setting)
    {
        var applied = Run(Engine(), apply, Begin(apply));
        backend.FailWriteNumber = backend.Writes.Count + Plan.Changes.Length - stepIndex;
        var rollback = For(HelperOperation.Rollback, applied);
        Assert.Equal(HelperRunStatus.RollbackIncomplete, Run(Engine(), rollback, Begin(rollback)).Status);
        Assert.Equal(HelperStepProgress.Restoring, store.Load(rollback.TransactionId!.Value)!.Steps[stepIndex].Progress);
        Assert.Equal(Plan.Changes[stepIndex].Desired, backend.Get(setting).Value);
        Assert.Equal(HelperRunStatus.RolledBack, Run(Engine(), rollback, Begin(rollback)).Status);
        Assert.Equal(HelperPolicyValue.Absent, backend.Get("access").Value);
        Assert.Equal(HelperPolicyValue.Absent, backend.Get("state").Value);
    }

    [Fact]
    public void AJournalEntryWithAnOutOfScopeStepCannotBeRestored()
    {
        var applied = Run(Engine(), apply, Begin(apply));
        var rollback = For(HelperOperation.Rollback, applied);
        var entry = store.Load(rollback.TransactionId!.Value)!;
        store.Save(entry with
        {
            Steps = entry.Steps.SetItem(1, entry.Steps[1] with
            {
                Address = new(@"USB\VID_1234&PID_9999\OTHER", "state")
            })
        });
        Assert.Equal(HelperRunStatus.UnknownTransaction, Run(Engine(), rollback, Begin(rollback)).Status);
        Assert.Equal(new[] { "access", "state" }, backend.Writes);
    }

    static HelperScope For(HelperOperation operation, HelperRunResult previous) =>
        new(operation, Target, Version, Assert.IsType<Guid>(previous.TransactionId));

    Guid Begin(HelperScope request, HelperBaseline? snapshot = null)
    {
        var result = gate.Begin(request, caller, snapshot ?? baseline);
        Assert.Equal(HelperDecision.ChallengeIssued, result.Decision);
        return Assert.IsType<Guid>(result.Nonce);
    }

    HelperRunResult Run(HelperTransactions engine, HelperScope request, Guid nonce, HelperBaseline? snapshot = null) =>
        engine.Execute(request, caller, snapshot ?? baseline, nonce, Evidence(HelperFactor.WindowsHello, nonce),
            Evidence(HelperFactor.ApplicationPassword, nonce));

    HelperFactorEvidence Evidence(HelperFactor factor, Guid nonce) => new(factor, true, Sid, caller.ElevatedSession, nonce);

    sealed class Backend : IHelperPolicyBackend
    {
        readonly Dictionary<HelperPolicyAddress, HelperBackendEntry> entries = new();
        long revision;
        public List<string> Reads { get; } = new();
        public List<string> Writes { get; } = new();
        public int FailReadNumber { get; set; }
        public int FailWriteNumber { get; set; }
        public int AcknowledgeWithoutPersisting { get; set; }

        public HelperBackendEntry Read(HelperPolicyAddress address)
        {
            Reads.Add(address.Setting);
            if (Reads.Count == FailReadNumber) throw new IOException("Fake backend disconnected.");
            return GetEntry(address);
        }

        HelperBackendEntry GetEntry(HelperPolicyAddress address) =>
            entries.GetValueOrDefault(address) ?? new(HelperPolicyValue.Absent, 0, null);

        public bool TryWrite(HelperPolicyAddress address, HelperBackendEntry expected,
            HelperPolicyValue value, Guid receipt, out HelperBackendEntry? written)
        {
            Writes.Add(address.Setting);
            if (Writes.Count == FailWriteNumber) throw new IOException("Fake backend disconnected.");
            if (GetEntry(address) != expected) { written = null; return false; }
            written = new HelperBackendEntry(value, ++revision, receipt);
            if (Writes.Count != AcknowledgeWithoutPersisting) entries[address] = written;
            return true;
        }

        public HelperBackendEntry Get(string setting) => GetEntry(new(Target, setting));

        public void External(string setting, HelperPolicyValue value) =>
            entries[new(Target, setting)] = new(value, ++revision, null);
    }

    sealed class Journal : IHelperJournalStore
    {
        readonly Dictionary<Guid, HelperJournalEntry> records = new();
        public int SaveAttempts { get; private set; }
        public Func<HelperJournalEntry, bool>? FailWhen { get; set; }
        public HelperJournalEntry? Load(Guid transactionId) => records.GetValueOrDefault(transactionId);
        public void Save(HelperJournalEntry entry)
        {
            SaveAttempts++;
            if (FailWhen?.Invoke(entry) == true)
            {
                FailWhen = null;
                throw new IOException("Fake journal interrupted.");
            }
            records[entry.Id] = entry;
        }
    }
}
