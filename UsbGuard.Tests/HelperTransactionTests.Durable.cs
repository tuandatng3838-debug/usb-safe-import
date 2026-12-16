using UsbGuard.Core.Helper;
using Xunit;

namespace UsbGuard.Tests;

public partial class HelperTransactionTests
{
    [Fact]
    public void CrashAfterFirstApplyWriteReopensAndRestoresOriginalAbsence()
    {
        using var data = new HelperJournalTestDatastore();
        backend.External("state", new("original"));
        var crash = CrashAfterWrite(backend);

        using (var store = data.Open())
        {
            var interrupted = Assert.Throws<SimulatedCrash>(() =>
                Run(new HelperTransactions(gate, crash, store), apply, Begin(apply)));
            Assert.Equal("access", interrupted.Setting);
        }

        Guid id = data.OnlyTransactionId();
        var rollback = new HelperScope(HelperOperation.Rollback, Target, Version, id);
        using (var reopened = data.Open())
        {
            var entry = Assert.IsType<HelperJournalEntry>(reopened.Load(id));
            Assert.Equal(HelperStepProgress.Applying, entry.Steps[0].Progress);
            Assert.Equal(HelperStepProgress.Pending, entry.Steps[1].Progress);
            Assert.Equal(entry.Steps[0].ApplyReceipt, backend.Get("access").Receipt);
            Assert.Equal(new HelperPolicyValue("once"), backend.Get("access").Value);
            Assert.Equal(HelperRunStatus.RolledBack, Run(new(gate, backend, reopened), rollback, Begin(rollback)).Status);
        }

        using var reopenedAgain = data.Open();
        Assert.Equal(HelperRunStatus.RolledBack, Run(new(gate, backend, reopenedAgain), rollback, Begin(rollback)).Status);
        Assert.Equal(HelperStepProgress.Restored, reopenedAgain.Load(id)!.Steps[0].Progress);
        Assert.Equal(HelperPolicyValue.Absent, backend.Get("access").Value);
        Assert.Equal(new HelperPolicyValue("original"), backend.Get("state").Value);
        Assert.Equal(new[] { "access", "access" }, backend.Writes);
    }

    [Fact]
    public void FailedInitialPersistPreventsPolicyWrites()
    {
        using var data = new HelperJournalTestDatastore();
        using (data.Open()) { }
        data.RejectSave("INSERT");

        using var store = data.Open();
        var failed = Run(new(gate, backend, store), apply, Begin(apply));
        Assert.Equal(HelperRunStatus.ApplyIncomplete, failed.Status);
        Assert.Empty(backend.Writes);
        Assert.Null(store.Load(Assert.IsType<Guid>(failed.TransactionId)));
    }

    [Fact]
    public void FailedApplyWriteReopensToIntentAndNeedsNoRestoreWrite()
    {
        using var data = new HelperJournalTestDatastore();
        backend.FailWriteNumber = 1;
        HelperRunResult failed;

        using (var store = data.Open())
            failed = Run(new(gate, backend, store), apply, Begin(apply));

        Assert.Equal(HelperRunStatus.ApplyIncomplete, failed.Status);
        var rollback = For(HelperOperation.Rollback, failed);
        var id = Assert.IsType<Guid>(failed.TransactionId);
        using var reopened = data.Open();
        Assert.Equal(HelperStepProgress.Applying, reopened.Load(id)!.Steps[0].Progress);
        Assert.Equal(HelperRunStatus.RolledBack, Run(new(gate, backend, reopened), rollback, Begin(rollback)).Status);
        Assert.Equal(HelperStepProgress.NotWritten, reopened.Load(id)!.Steps[0].Progress);
        Assert.Equal(HelperPolicyValue.Absent, backend.Get("access").Value);
        Assert.Equal(new[] { "access" }, backend.Writes);
    }

    [Fact]
    public void ReopenedRollbackRetriesIncompleteStepAndRetainsExternalConflict()
    {
        using var data = new HelperJournalTestDatastore();
        HelperRunResult applied;
        using (var store = data.Open())
            applied = Run(new(gate, backend, store), apply, Begin(apply));

        Assert.Equal(HelperRunStatus.Applied, applied.Status);
        backend.External("access", new("once"));
        var external = backend.Get("access");
        backend.FailWriteNumber = 3;
        var rollback = For(HelperOperation.Rollback, applied);
        var id = Assert.IsType<Guid>(applied.TransactionId);

        using (var reopened = data.Open())
        {
            Assert.Equal(HelperRunStatus.RollbackIncomplete, Run(new(gate, backend, reopened), rollback, Begin(rollback)).Status);
            Assert.Equal(HelperStepProgress.Restoring, reopened.Load(id)!.Steps[1].Progress);
            Assert.Equal(new HelperPolicyValue("disabled"), backend.Get("state").Value);
        }

        using (var reopened = data.Open())
        {
            Assert.Equal(HelperRunStatus.RollbackIncomplete, Run(new(gate, backend, reopened), rollback, Begin(rollback)).Status);
            var entry = Assert.IsType<HelperJournalEntry>(reopened.Load(id));
            Assert.Equal(HelperStepProgress.RollbackConflict, entry.Steps[0].Progress);
            Assert.Equal(HelperStepProgress.Restored, entry.Steps[1].Progress);
            Assert.Equal(HelperPolicyValue.Absent, backend.Get("state").Value);
            Assert.Equal(external, backend.Get("access"));
        }

        using var reopenedAgain = data.Open();
        Assert.Equal(HelperRunStatus.RollbackIncomplete, Run(new(gate, backend, reopenedAgain), rollback, Begin(rollback)).Status);
        Assert.Equal(new[] { "access", "state", "state", "state" }, backend.Writes);
        Assert.Equal(external, backend.Get("access"));
    }

    [Fact]
    public void CrashAfterRestoreWriteReopensWithoutRepeatingThatWrite()
    {
        using var data = new HelperJournalTestDatastore();
        HelperScope rollback;
        using (var store = data.Open())
        {
            var applied = Run(new(gate, backend, store), apply, Begin(apply));
            Assert.Equal(HelperRunStatus.Applied, applied.Status);
            rollback = For(HelperOperation.Rollback, applied);
            var crash = Assert.Throws<SimulatedCrash>(() =>
                Run(new HelperTransactions(gate, CrashAfterWrite(backend), store), rollback, Begin(rollback)));
            Assert.Equal("state", crash.Setting);
        }

        using var reopened = data.Open();
        var id = Assert.IsType<Guid>(rollback.TransactionId);
        var interrupted = Assert.IsType<HelperJournalEntry>(reopened.Load(id));
        Assert.Equal(HelperStepProgress.Restoring, interrupted.Steps[1].Progress);
        Assert.Equal(interrupted.Steps[1].RestoreReceipt, backend.Get("state").Receipt);
        Assert.Equal(HelperRunStatus.RolledBack, Run(new(gate, backend, reopened), rollback, Begin(rollback)).Status);
        Assert.Equal(new[] { "access", "state", "state", "access" }, backend.Writes);
    }

    [Fact]
    public void CorruptJournalCannotVerifyOrRestorePolicyValues()
    {
        using var data = new HelperJournalTestDatastore();
        HelperRunResult applied;
        using (var store = data.Open())
            applied = Run(new(gate, backend, store), apply, Begin(apply));

        Assert.Equal(HelperRunStatus.Applied, applied.Status);
        data.ReplacePayload("json_set(payload, '$.Steps[1].Progress', 99)");
        var verify = For(HelperOperation.Verify, applied);
        var rollback = For(HelperOperation.Rollback, applied);
        using var reopened = data.Open();
        var dispatcher = new HelperTransactions(gate, backend, reopened);
        Assert.Equal(HelperRunStatus.VerificationMismatch, Run(dispatcher, verify, Begin(verify)).Status);
        Assert.Equal(HelperRunStatus.RollbackIncomplete, Run(dispatcher, rollback, Begin(rollback)).Status);
        Assert.Equal(new[] { "access", "state" }, backend.Writes);
        Assert.Equal(new HelperPolicyValue("once"), backend.Get("access").Value);
        Assert.Equal(new HelperPolicyValue("disabled"), backend.Get("state").Value);
    }

    [Fact]
    public async Task ConcurrentRollbackDispatchersShareOwnershipAndRestoreEachStepOnce()
    {
        using var data = new HelperJournalTestDatastore();
        using var store = data.Open();
        var applied = Run(new(gate, backend, store), apply, Begin(apply));
        Assert.Equal(HelperRunStatus.Applied, applied.Status);
        var rollback = For(HelperOperation.Rollback, applied);
        Guid[] nonces = [Begin(rollback), Begin(rollback)];

        using var releaseFirst = new ManualResetEventSlim();
        var firstRestored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pause = new ObserveWrite(backend, setting =>
        {
            if (setting != "state") return;
            firstRestored.SetResult();
            Assert.True(releaseFirst.Wait(TimeSpan.FromSeconds(10)));
        });
        Task<HelperRunResult> first = Task.Run(() => Run(new(gate, pause, store), rollback, nonces[0]));
        Task<HelperRunResult> second = Task.Run(async () =>
        {
            await firstRestored.Task.WaitAsync(TimeSpan.FromSeconds(10));
            secondStarted.SetResult();
            return Run(new(gate, backend, store), rollback, nonces[1]);
        });
        try
        {
            await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await Assert.ThrowsAsync<TimeoutException>(() => second.WaitAsync(TimeSpan.FromMilliseconds(200)));
        }
        finally
        {
            releaseFirst.Set();
            await Task.WhenAll(first, second);
        }

        Assert.All(new[] { await first, await second }, result => Assert.Equal(HelperRunStatus.RolledBack, result.Status));
        Assert.Equal(new[] { "access", "state", "state", "access" }, backend.Writes);
    }

    sealed class SimulatedCrash(string setting) : Exception
    {
        public string Setting { get; } = setting;
    }

    static IHelperPolicyBackend CrashAfterWrite(Backend backend) =>
        new ObserveWrite(backend, setting => throw new SimulatedCrash(setting));

    sealed class ObserveWrite(Backend backend, Action<string> afterWrite) : IHelperPolicyBackend
    {
        public HelperBackendEntry Read(HelperPolicyAddress address) => backend.Read(address);

        public bool TryWrite(HelperPolicyAddress address, HelperBackendEntry expected, HelperPolicyValue value,
            Guid receipt, out HelperBackendEntry? written)
        {
            bool succeeded = backend.TryWrite(address, expected, value, receipt, out written);
            if (succeeded) afterWrite(address.Setting);
            return succeeded;
        }
    }
}
