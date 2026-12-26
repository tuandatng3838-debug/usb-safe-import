using System.Runtime.Versioning;
using Microsoft.Win32;
using UsbGuard.Core.Helper;
using UsbGuard.Helper;
using Xunit;

[SupportedOSPlatform("windows")]
internal static class Program
{
    const string Pny = @"USBSTOR\DISK&VEN_PNY&PROD_USB_FLASH_DRIVE&REV_8.07\00000001&0";
    static readonly HelperPolicyAddress Address = new(Pny, WindowsDevicePolicyBackend.Setting);

    static int Main()
    {
        Action[] cases = [ApplyAndRollbackPreserveUnrelatedPolicy, ExistingPolicyIsNotOverwritten,
            ExternalChangedThenRestoredValueInvalidatesOwnership, ConcurrentRegistryWriteInvalidatesAtomicCommit,
            UnsealedReceiptDoesNotAuthorizeRollback, DurableRecoveryAfterSealedWrite, ConflictJournalAndIndependentRecovery];
        foreach (var test in cases)
        {
            try { test(); Console.WriteLine("PASS " + test.Method.Name); }
            catch (Exception error) { Console.Error.WriteLine("FAIL " + test.Method.Name + ": " + error); return 1; }
        }
        ObserveIdenticalWrite();
        return 0;
    }
    public static void ApplyAndRollbackPreserveUnrelatedPolicy()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new Scratch();
        using (var key = fixture.Root.CreateSubKey(fixture.PolicyPath)) key.SetValue("Unrelated", 9);
        var before = fixture.Backend.Read(Address);
        Assert.Equal(HelperPolicyValue.Absent, before.Value);
        Guid apply = Guid.NewGuid();
        Assert.True(fixture.Backend.TryWrite(Address, before, WindowsDevicePolicyBackend.Denied, apply, out var applied));
        Assert.Equal(apply, applied!.Receipt);
        Assert.Equal(applied, fixture.Backend.Read(Address));
        using (var key = fixture.Root.OpenSubKey(fixture.PolicyPath)!)
        {
            Assert.Equal(1, key.GetValue("DenyInstanceIDs"));
            Assert.Equal(1, key.GetValue("DenyInstanceIDsRetroactive"));
            Assert.Equal(9, key.GetValue("Unrelated"));
        }
        using (var list = fixture.Root.OpenSubKey(fixture.PolicyPath + @"\DenyInstanceIDs")!)
            Assert.Equal(Pny, list.GetValue("1"));
        Guid restore = Guid.NewGuid();
        Assert.True(fixture.Backend.TryWrite(Address, applied, before.Value, restore, out var restored));
        Assert.Equal(HelperPolicyValue.Absent, restored!.Value);
        Assert.Equal(restore, restored.Receipt);
        using var after = fixture.Root.OpenSubKey(fixture.PolicyPath)!;
        Assert.Null(after.GetValue("DenyInstanceIDs"));
        Assert.Null(after.GetValue("DenyInstanceIDsRetroactive"));
        Assert.Equal(9, after.GetValue("Unrelated"));
    }

    public static void ExistingPolicyIsNotOverwritten()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new Scratch();
        using (var key = fixture.Root.CreateSubKey(fixture.PolicyPath)) key.SetValue("DenyInstanceIDs", 0);
        var state = fixture.Backend.Read(Address);
        Assert.False(fixture.Backend.TryWrite(Address, state, WindowsDevicePolicyBackend.Denied, Guid.NewGuid(), out _));
        using var after = fixture.Root.OpenSubKey(fixture.PolicyPath)!;
        Assert.Equal(0, after.GetValue("DenyInstanceIDs"));
    }

    public static void ExternalChangedThenRestoredValueInvalidatesOwnership()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new Scratch();
        var before = fixture.Backend.Read(Address);
        Assert.True(fixture.Backend.TryWrite(Address, before, WindowsDevicePolicyBackend.Denied, Guid.NewGuid(), out var applied));
        Thread.Sleep(30);
        using (var list = fixture.Root.OpenSubKey(fixture.PolicyPath + @"\DenyInstanceIDs", true)!)
        {
            list.SetValue("1", "external", RegistryValueKind.String);
            list.SetValue("1", Pny, RegistryValueKind.String);
        }
        var actual = fixture.Backend.Read(Address);
        Assert.Null(actual.Receipt);
        Assert.False(fixture.Backend.TryWrite(Address, applied!, before.Value, Guid.NewGuid(), out _));
        using var still = fixture.Root.OpenSubKey(fixture.PolicyPath + @"\DenyInstanceIDs")!;
        Assert.Equal(Pny, still.GetValue("1"));
    }

    static void ObserveIdenticalWrite()
    {
        using var fixture = new Scratch();
        Assert.True(fixture.Backend.TryWrite(Address, fixture.Backend.Read(Address),
            WindowsDevicePolicyBackend.Denied, Guid.NewGuid(), out _));
        using (var list = fixture.Root.OpenSubKey(fixture.PolicyPath + @"\DenyInstanceIDs", true)!)
            list.SetValue("1", Pny, RegistryValueKind.String);
        Console.WriteLine("OBSERVATION identical registry write invalidates ownership=" +
            (fixture.Backend.Read(Address).Receipt is null));
    }

    static void DurableRecoveryAfterSealedWrite()
    {
        using var fixture = new Scratch();
        string file = Path.Combine(Path.GetTempPath(), "UsbGuard-WindowsPolicySmoke-" + Guid.NewGuid().ToString("N") + ".sqlite");
        try
        {
            var plan = new HelperPolicyPlan(Pny, "test", [new(WindowsDevicePolicyBackend.Setting, WindowsDevicePolicyBackend.Denied)]);
            var baseline = new HelperBaseline("test", [Pny], [], [plan]);
            var gate = new HelperAuthorization(TimeProvider.System);
            var caller = new HelperElevatedContext("S-1-5-21-10-20-30-1001", "S-1-5-21-10-20-30-1001", true, Guid.NewGuid());
            var scope = new HelperScope(HelperOperation.Apply, Pny, "test");
            HelperRunResult Run(HelperTransactions engine, HelperScope request)
            {
                Guid nonce = gate.Begin(request, caller, baseline).Nonce!.Value;
                return engine.Execute(request, caller, baseline, nonce,
                    new(HelperFactor.WindowsHello, true, caller.ElevatedSid, caller.ElevatedSession, nonce),
                    new(HelperFactor.ApplicationPassword, true, caller.ElevatedSid, caller.ElevatedSession, nonce));
            }
            HelperRunResult interrupted;
            using (var store = new SqliteHelperJournalStore(file))
                interrupted = Run(new(gate, fixture.Backend, new InterruptedJournal(store)), scope);
            Assert.Equal(HelperRunStatus.ApplyIncomplete, interrupted.Status);
            using var reopened = new SqliteHelperJournalStore(file);
            Assert.Equal(HelperStepProgress.Applying, reopened.Load(interrupted.TransactionId!.Value)!.Steps[0].Progress);
            var rollback = new HelperScope(HelperOperation.Rollback, Pny, "test", interrupted.TransactionId);
            var engine = new HelperTransactions(gate, fixture.Backend, reopened);
            Assert.Equal(HelperRunStatus.RolledBack, Run(engine, rollback).Status);
            Assert.Equal(HelperPolicyValue.Absent, fixture.Backend.Read(Address).Value);
            Assert.Equal(HelperRunStatus.RolledBack, Run(engine, rollback).Status);
        }
        finally
        {
            File.Delete(file);
            File.Delete(file + ".writer");
        }
    }

    sealed class InterruptedJournal(SqliteHelperJournalStore store) : IHelperJournalStore
    {
        public HelperJournalEntry? Load(Guid transactionId) => store.Load(transactionId);
        public void Save(HelperJournalEntry entry)
        {
            if (entry.Steps.Any(step => step.Progress == HelperStepProgress.Applied))
                throw new IOException("Simulated interruption before journal confirmation.");
            store.Save(entry);
        }
    }

    static void ConflictJournalAndIndependentRecovery()
    {
        using var fixture = new Scratch();
        string file = Path.Combine(Path.GetTempPath(), "UsbGuard-WindowsPolicySmoke-" + Guid.NewGuid().ToString("N") + ".sqlite");
        try
        {
            var plan = new HelperPolicyPlan(Pny, "test", [new(WindowsDevicePolicyBackend.Setting, WindowsDevicePolicyBackend.Denied)]);
            var baseline = new HelperBaseline("test", [Pny], [], [plan]);
            var gate = new HelperAuthorization(TimeProvider.System);
            var caller = new HelperElevatedContext("S-1-5-21-10-20-30-1001", "S-1-5-21-10-20-30-1001", true, Guid.NewGuid());
            HelperRunResult Run(HelperTransactions engine, HelperScope scope)
            {
                Guid nonce = gate.Begin(scope, caller, baseline).Nonce!.Value;
                return engine.Execute(scope, caller, baseline, nonce,
                    new(HelperFactor.WindowsHello, true, caller.ElevatedSid, caller.ElevatedSession, nonce),
                    new(HelperFactor.ApplicationPassword, true, caller.ElevatedSid, caller.ElevatedSession, nonce));
            }
            HelperRunResult applied;
            using (var store = new SqliteHelperJournalStore(file))
                applied = Run(new(gate, fixture.Backend, store), new(HelperOperation.Apply, Pny, "test"));
            Assert.Equal(HelperRunStatus.Applied, applied.Status);

            using (var policy = fixture.Root.OpenSubKey(fixture.PolicyPath, true)!)
            {
                policy.SetValue("DenyInstanceIDsRetroactive", 0);
                policy.SetValue("ExternalKeep", "outside change");
            }
            using (var store = new SqliteHelperJournalStore(file))
            {
                var result = Run(new(gate, fixture.Backend, store),
                    new(HelperOperation.Rollback, Pny, "test", applied.TransactionId));
                Assert.Equal(HelperRunStatus.RollbackIncomplete, result.Status);
                Assert.Equal(HelperStepProgress.RollbackConflict, store.Load(applied.TransactionId!.Value)!.Steps[0].Progress);
            }

            // Independent operator reviews the conflicting fixture values and restores
            // only the test-owned policy entries, leaving an unrelated external value.
            using (var policy = fixture.Root.OpenSubKey(fixture.PolicyPath, true)!)
            using (var list = fixture.Root.OpenSubKey(fixture.PolicyPath + @"\DenyInstanceIDs", true)!)
            {
                Assert.Equal(1, policy.GetValue("DenyInstanceIDs"));
                Assert.Equal(0, policy.GetValue("DenyInstanceIDsRetroactive"));
                Assert.Equal("outside change", policy.GetValue("ExternalKeep"));
                Assert.Equal(Pny, list.GetValue("1"));
                list.DeleteValue("1");
                policy.DeleteValue("DenyInstanceIDs");
                policy.DeleteValue("DenyInstanceIDsRetroactive");
                Assert.Equal("outside change", policy.GetValue("ExternalKeep"));
            }
            Assert.Equal(HelperPolicyValue.Absent, fixture.Backend.Read(Address).Value);
        }
        finally
        {
            File.Delete(file);
            File.Delete(file + ".writer");
        }
    }

    public static void ConcurrentRegistryWriteInvalidatesAtomicCommit()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new Scratch();
        using (var key = fixture.Root.CreateSubKey(fixture.PolicyPath)) key.SetValue("test", "before");
        using var tx = new RegistryTransaction();
        using var transacted = tx.Open(fixture.Root, fixture.PolicyPath)!;
        transacted.SetValue("test", "transaction");
        using (var outside = fixture.Root.OpenSubKey(fixture.PolicyPath, true)!)
            outside.SetValue("test", "external");
        Assert.Throws<IOException>(tx.Commit);
        using var after = fixture.Root.OpenSubKey(fixture.PolicyPath)!;
        Assert.Equal("external", after.GetValue("test"));
    }

    public static void UnsealedReceiptDoesNotAuthorizeRollback()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new Scratch();
        var before = fixture.Backend.Read(Address);
        Assert.True(fixture.Backend.TryWrite(Address, before, WindowsDevicePolicyBackend.Denied, Guid.NewGuid(), out var applied));
        using (var marker = fixture.Root.OpenSubKey(fixture.ReceiptPath, true)!)
            marker.SetValue("PolicyReceipt", System.Text.Json.JsonSerializer.Serialize(new { Target = Pny, Receipt = applied!.Receipt, Revision = (long?)null }));
        var actual = fixture.Backend.Read(Address);
        Assert.Null(actual.Receipt);
        Assert.False(fixture.Backend.TryWrite(Address, actual, before.Value, Guid.NewGuid(), out _));
    }

    [SupportedOSPlatform("windows")]
    sealed class Scratch : IDisposable
    {
        readonly string path = @"Software\UsbGuard.Tests\" + Guid.NewGuid().ToString("N");
        public RegistryKey Root { get; } = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        public string PolicyPath => path + @"\Policy";
        public string ReceiptPath => path + @"\Receipt";
        public WindowsDevicePolicyBackend Backend => new(Root, PolicyPath, ReceiptPath);
        public void Dispose()
        {
            Root.DeleteSubKeyTree(path, false);
            Root.Dispose();
        }
    }
}
