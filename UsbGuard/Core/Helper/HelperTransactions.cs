using System.Collections.Immutable;

namespace UsbGuard.Core.Helper;

// These are policy-model values and symbolic settings. No contract here addresses the OS.
internal readonly record struct HelperPolicyValue(string? Text)
{
    public static HelperPolicyValue Absent => default;
}

internal sealed record HelperPolicyAddress(string Target, string Setting);
internal sealed record HelperBackendEntry(HelperPolicyValue Value, long Revision, Guid? Receipt);
internal sealed record HelperMutation(string Setting, HelperPolicyValue Desired);
internal sealed record HelperPolicyPlan(string Target, string BaselineVersion, ImmutableArray<HelperMutation> Changes)
{
    public bool HasSameChanges(HelperPolicyPlan other) =>
        string.Equals(BaselineVersion, other.BaselineVersion, StringComparison.Ordinal) &&
        (Changes.IsDefault || other.Changes.IsDefault
            ? Changes.IsDefault && other.Changes.IsDefault
            : Changes.SequenceEqual(other.Changes));
}

internal interface IHelperPolicyBackend
{
    HelperBackendEntry Read(HelperPolicyAddress address);

    // A successful write atomically compares the entire expected state and records
    // its receipt. False means no write. An I/O failure can leave the outcome uncertain.
    bool TryWrite(HelperPolicyAddress address, HelperBackendEntry expected, HelperPolicyValue value,
        Guid receipt, out HelperBackendEntry? written);
}

internal interface IHelperJournalStore
{
    HelperJournalEntry? Load(Guid transactionId);

    // The journal adapter must atomically persist the entry before returning.
    void Save(HelperJournalEntry entry);
}

internal enum HelperStepProgress
{
    Pending, Unchanged, Applying, Applied, ApplyConflict, NotWritten,
    Restoring, Restored, RollbackConflict
}

internal sealed record HelperJournalStep(HelperPolicyAddress Address, HelperBackendEntry Before,
    HelperPolicyValue Desired, Guid ApplyReceipt, Guid RestoreReceipt, HelperStepProgress Progress,
    HelperBackendEntry? AppliedState = null);
internal sealed record HelperJournalEntry(Guid Id, string Target, string BaselineVersion,
    ImmutableArray<HelperJournalStep> Steps);

internal enum HelperRunStatus
{
    Denied, InvalidPlan, UnknownTransaction, Applied, ApplyIncomplete,
    Verified, VerificationMismatch, RolledBack, RollbackIncomplete, DryRunReady, DryRunIncomplete
}

internal sealed record HelperPreviewStep(HelperPolicyAddress Address, HelperPolicyValue From, HelperPolicyValue To);
// Apply reads fresh state and uses its own transaction and consent.
internal sealed record HelperPolicyPreview(ImmutableArray<HelperPreviewStep> Apply, ImmutableArray<HelperPreviewStep> Rollback);
internal sealed record HelperRunResult(HelperDecision Authorization, HelperRunStatus Status,
    Guid? TransactionId = null, HelperPolicyPreview? Preview = null);

// Contains no native backend, privilege discovery, or host entry point. The model
// refuses to restore a value whose exact revision and write receipt it cannot prove.
// Use one active dispatcher per journal. Starting a second process requires an
// exclusive writer or journal compare-and-swap adapter that this model does not implement.
internal sealed class HelperTransactions(HelperAuthorization authorization, IHelperPolicyBackend backend,
    IHelperJournalStore journal)
{
    readonly object sync = new();

    public HelperRunResult Execute(HelperScope request, HelperElevatedContext? principal, HelperBaseline? baseline,
        Guid nonce, HelperFactorEvidence? hello, HelperFactorEvidence? password)
    {
        lock (sync)
        {
            var decision = authorization.Authorize(request, principal, baseline, nonce, hello, password);
            if (decision != HelperDecision.Authorized) return new(decision, HelperRunStatus.Denied);

            Guid? id = request.TransactionId;
            var plan = baseline!.PlanFor(request.Target!);
            HelperRunStatus status;
            try
            {
                if (request.Operation == HelperOperation.DryRun) return Preview(request, plan);

                id ??= Guid.NewGuid();
                status = request.Operation switch
                {
                    HelperOperation.Apply => Apply(id.Value, request, plan),
                    HelperOperation.Verify => Review(id.Value, request, plan, Verify),
                    HelperOperation.Rollback => Review(id.Value, request, plan, Rollback),
                    _ => HelperRunStatus.Denied
                };
            }
            catch (IOException)
            {
                status = request.Operation switch
                {
                    HelperOperation.Apply => HelperRunStatus.ApplyIncomplete,
                    HelperOperation.Rollback => HelperRunStatus.RollbackIncomplete,
                    HelperOperation.DryRun => HelperRunStatus.DryRunIncomplete,
                    _ => HelperRunStatus.VerificationMismatch
                };
            }
            return new(decision, status, id);
        }
    }

    ImmutableArray<(HelperPolicyAddress Address, HelperBackendEntry Before, HelperPolicyValue Desired)> ReadPlan(
        HelperScope request, HelperPolicyPlan? plan)
    {
        if (plan is null || plan.Changes.IsDefaultOrEmpty ||
            !string.Equals(plan.Target, request.Target, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(plan.BaselineVersion, request.BaselineVersion, StringComparison.Ordinal) ||
            plan.Changes.Any(change => change is null || string.IsNullOrWhiteSpace(change.Setting)) ||
            plan.Changes.Select(change => change.Setting).Distinct(StringComparer.OrdinalIgnoreCase).Count() != plan.Changes.Length)
            return default;

        string target = request.Target!.ToUpperInvariant();
        return plan.Changes.Select(change =>
        {
            var address = new HelperPolicyAddress(target, change.Setting);
            return (address, backend.Read(address), change.Desired);
        }).ToImmutableArray();
    }

    HelperRunResult Preview(HelperScope request, HelperPolicyPlan? plan)
    {
        var snapshot = ReadPlan(request, plan);
        if (snapshot.IsDefault) return new(HelperDecision.Authorized, HelperRunStatus.InvalidPlan);

        var apply = snapshot.Where(step => step.Before.Value != step.Desired)
            .Select(step => new HelperPreviewStep(step.Address, step.Before.Value, step.Desired)).ToImmutableArray();
        var rollback = apply.Reverse().Select(step => new HelperPreviewStep(step.Address, step.To, step.From)).ToImmutableArray();
        return new(HelperDecision.Authorized, HelperRunStatus.DryRunReady, Preview: new(apply, rollback));
    }

    HelperRunStatus Apply(Guid id, HelperScope request, HelperPolicyPlan? plan)
    {
        var snapshot = ReadPlan(request, plan);
        if (snapshot.IsDefault) return HelperRunStatus.InvalidPlan;

        var steps = snapshot.Select(step => new HelperJournalStep(step.Address, step.Before, step.Desired,
            Guid.NewGuid(), Guid.NewGuid(), step.Before.Value == step.Desired ? HelperStepProgress.Unchanged :
                HelperStepProgress.Pending)).ToImmutableArray();
        var entry = new HelperJournalEntry(id, steps[0].Address.Target, request.BaselineVersion!, steps);
        journal.Save(entry);

        for (int i = 0; i < entry.Steps.Length; i++)
        {
            var step = entry.Steps[i];
            if (step.Progress == HelperStepProgress.Unchanged) continue;
            entry = SaveStep(entry, i, step with { Progress = HelperStepProgress.Applying });
            if (!backend.TryWrite(step.Address, step.Before, step.Desired, step.ApplyReceipt, out var written))
            {
                SaveStep(entry, i, step with { Progress = HelperStepProgress.ApplyConflict });
                return HelperRunStatus.ApplyIncomplete;
            }
            if (!MatchesReceipt(written, step.ApplyReceipt, step.Desired))
                return HelperRunStatus.ApplyIncomplete;
            entry = SaveStep(entry, i, step with { Progress = HelperStepProgress.Applied, AppliedState = written });
        }
        return HelperRunStatus.Applied;
    }

    HelperRunStatus Review(Guid id, HelperScope request, HelperPolicyPlan? plan,
        Func<HelperJournalEntry, HelperRunStatus> review)
    {
        var entry = journal.Load(id);
        if (entry is null || entry.Id != id || plan is null || plan.Changes.IsDefaultOrEmpty ||
            entry.Steps.IsDefaultOrEmpty || entry.Steps.Length != plan.Changes.Length ||
            !string.Equals(entry.Target, request.Target, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(entry.BaselineVersion, request.BaselineVersion, StringComparison.Ordinal) ||
            !string.Equals(plan.BaselineVersion, request.BaselineVersion, StringComparison.Ordinal) ||
            !entry.Steps.Zip(plan.Changes).All(pair => StepIsScoped(pair.First, pair.Second, entry.Target)))
            return HelperRunStatus.UnknownTransaction;
        return review(entry);
    }

    static bool StepIsScoped(HelperJournalStep step, HelperMutation change, string target) =>
        string.Equals(step.Address.Target, target, StringComparison.Ordinal) &&
        string.Equals(step.Address.Setting, change.Setting, StringComparison.Ordinal) &&
        step.Desired == change.Desired && step.ApplyReceipt != Guid.Empty && step.RestoreReceipt != Guid.Empty &&
        step.ApplyReceipt != step.RestoreReceipt &&
        (step.Progress is not (HelperStepProgress.Applied or HelperStepProgress.Restoring) ||
            MatchesReceipt(step.AppliedState, step.ApplyReceipt, step.Desired));

    HelperRunStatus Verify(HelperJournalEntry entry)
    {
        foreach (var step in entry.Steps)
        {
            HelperBackendEntry? expected = step.Progress switch
            {
                HelperStepProgress.Applied => step.AppliedState,
                HelperStepProgress.Unchanged => step.Before,
                _ => null
            };
            if (expected is null || backend.Read(step.Address) != expected) return HelperRunStatus.VerificationMismatch;
        }
        return HelperRunStatus.Verified;
    }

    HelperRunStatus Rollback(HelperJournalEntry entry)
    {
        bool conflict = false;
        for (int i = entry.Steps.Length - 1; i >= 0; i--)
        {
            var step = entry.Steps[i];
            if (step.Progress == HelperStepProgress.RollbackConflict) conflict = true;
            if (step.Progress is not (HelperStepProgress.Applying or HelperStepProgress.Applied or HelperStepProgress.Restoring))
                continue;

            var current = backend.Read(step.Address);
            if (step.Progress == HelperStepProgress.Restoring && MatchesReceipt(current, step.RestoreReceipt, step.Before.Value))
            {
                entry = SaveStep(entry, i, step with { Progress = HelperStepProgress.Restored });
                continue;
            }
            if (step.Progress == HelperStepProgress.Applying && current == step.Before)
            {
                entry = SaveStep(entry, i, step with { Progress = HelperStepProgress.NotWritten });
                continue;
            }

            bool owned = step.Progress == HelperStepProgress.Applying
                ? MatchesReceipt(current, step.ApplyReceipt, step.Desired)
                : current == step.AppliedState;
            if (!owned)
            {
                entry = SaveStep(entry, i, step with { Progress = HelperStepProgress.RollbackConflict });
                conflict = true;
                continue;
            }

            step = step with { Progress = HelperStepProgress.Restoring, AppliedState = current };
            entry = SaveStep(entry, i, step);
            if (!backend.TryWrite(step.Address, current, step.Before.Value, step.RestoreReceipt, out var restored))
            {
                entry = SaveStep(entry, i, step with { Progress = HelperStepProgress.RollbackConflict });
                conflict = true;
                continue;
            }
            if (!MatchesReceipt(restored, step.RestoreReceipt, step.Before.Value))
                return HelperRunStatus.RollbackIncomplete;
            entry = SaveStep(entry, i, step with { Progress = HelperStepProgress.Restored });
        }
        return conflict ? HelperRunStatus.RollbackIncomplete : HelperRunStatus.RolledBack;
    }

    HelperJournalEntry SaveStep(HelperJournalEntry entry, int index, HelperJournalStep step)
    {
        var updated = entry with { Steps = entry.Steps.SetItem(index, step) };
        journal.Save(updated);
        return updated;
    }

    static bool MatchesReceipt(HelperBackendEntry? state, Guid receipt, HelperPolicyValue value) =>
        state is not null && state.Receipt == receipt && state.Value == value;
}
