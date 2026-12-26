using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Runtime.Versioning;
using System.Text.Json;
using Microsoft.Win32;
using UsbGuard.Core.Helper;

namespace UsbGuard.Helper;

// One logical mutation covers the two enable flags and the exact instance ID.
// Existing deny lists (including disabled configuration) are left to their administrator.
[SupportedOSPlatform("windows")]
internal sealed class WindowsDevicePolicyBackend(RegistryKey root, string policyPath, string receiptPath) : IHelperPolicyBackend
{
    public const string PolicyPath = @"SOFTWARE\Policies\Microsoft\Windows\DeviceInstall\Restrictions";
    public const string ReceiptPath = @"SOFTWARE\UsbGuard\Helper";
    public const string Setting = "DenyExactStorageInstance";
    public static readonly HelperPolicyValue Denied = new("deny");
    static readonly HelperPolicyValue Foreign = new("foreign");
    const string Deny = "DenyInstanceIDs";
    const string Retroactive = "DenyInstanceIDsRetroactive";
    const string Entry = "1";
    const string MarkerValue = "PolicyReceipt";

    sealed record PolicySnapshot(long RootTime, long ListTime, string Kind)
    {
        public long Revision => BinaryPrimitives.ReadInt64LittleEndian(
            SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { RootTime, ListTime, Kind })));
    }
    sealed record Marker(string Target, Guid Receipt, long? Revision);

    public HelperBackendEntry Read(HelperPolicyAddress address)
    {
        CheckAddress(address);
        using var tx = new RegistryTransaction();
        return Read(tx, address);
    }

    HelperBackendEntry Read(RegistryTransaction tx, HelperPolicyAddress address)
    {
        var snapshot = Snapshot(tx, address.Target);
        var marker = ReadMarker(tx);
        return EntryFor(address, snapshot, marker);
    }

    static HelperBackendEntry EntryFor(HelperPolicyAddress address, PolicySnapshot snapshot, Marker? marker)
    {
        Guid? receipt = marker is not null && marker.Target == address.Target && marker.Revision == snapshot.Revision
            ? marker.Receipt : null;
        HelperPolicyValue value = snapshot.Kind == "absent" ? HelperPolicyValue.Absent :
            snapshot.Kind == "deny" && receipt.HasValue ? Denied : Foreign;
        return new(value, snapshot.Revision, receipt);
    }

    public bool TryWrite(HelperPolicyAddress address, HelperBackendEntry expected, HelperPolicyValue value,
        Guid receipt, out HelperBackendEntry? written)
    {
        CheckAddress(address);
        written = null;
        if (receipt == Guid.Empty ||
            (expected.Value != HelperPolicyValue.Absent || value != Denied) &&
            (expected.Value != Denied || value != HelperPolicyValue.Absent || expected.Receipt is null))
            return false;

        // An unsealed marker makes an interrupted commit visible, never owned.
        using (var tx = new RegistryTransaction())
        {
            var snapshot = Snapshot(tx, address.Target);
            if (EntryFor(address, snapshot, ReadMarker(tx)) != expected) return false;
            using var policy = tx.Open(root, policyPath, create: true, expectedExisting: snapshot.RootTime != 0)!;
            using var list = tx.Open(root, policyPath + "\\" + Deny, create: true, expectedExisting: snapshot.ListTime != 0)!;
            if (Snapshot(tx, address.Target).Kind != snapshot.Kind)
                return false;
            using var metadata = tx.Open(root, receiptPath, create: true)!;
            if (value == Denied)
            {
                policy.SetValue(Deny, 1, RegistryValueKind.DWord);
                policy.SetValue(Retroactive, 1, RegistryValueKind.DWord);
                list.SetValue(Entry, address.Target, RegistryValueKind.String);
            }
            else
            {
                list.DeleteValue(Entry, false);
                policy.DeleteValue(Retroactive, false);
                policy.DeleteValue(Deny, false);
            }
            metadata.SetValue(MarkerValue, JsonSerializer.Serialize(new Marker(address.Target, receipt, null)));
            tx.Commit();
        }

        // TxR exposes the pre-commit key timestamp while a transaction is active.
        // Seal only the observed post-commit state. An interruption before sealing
        // requires independent recovery; the core must never infer ownership from value alone.
        using (var tx = new RegistryTransaction())
        {
            var snapshot = Snapshot(tx, address.Target);
            var marker = ReadMarker(tx);
            if (marker != new Marker(address.Target, receipt, null) ||
                snapshot.Kind != (value == Denied ? "deny" : "absent"))
                throw new IOException("Policy changed before its receipt could be sealed.");
            using var metadata = tx.Open(root, receiptPath)!;
            metadata.SetValue(MarkerValue, JsonSerializer.Serialize(new Marker(address.Target, receipt, snapshot.Revision)));
            tx.Commit();
        }
        var confirmed = Read(address);
        if (confirmed.Value != value || confirmed.Receipt != receipt)
            throw new IOException("Policy commit could not be verified.");
        written = confirmed;
        return true;
    }

    PolicySnapshot Snapshot(RegistryTransaction tx, string target)
    {
        using var policy = tx.Open(root, policyPath);
        using var list = tx.Open(root, policyPath + "\\" + Deny);
        object? deny = policy?.GetValue(Deny);
        object? retroactive = policy?.GetValue(Retroactive);
        string[] listNames = list?.GetValueNames() ?? [];
        string kind = deny is null && retroactive is null && listNames.Length == 0 ? "absent" :
            deny is int d && d == 1 && retroactive is int r && r == 1 &&
            listNames is [Entry] && list?.GetValue(Entry) is string id &&
            string.Equals(id, target, StringComparison.OrdinalIgnoreCase) ? "deny" : "foreign";
        return new(RegistryTransaction.LastWrite(policy), RegistryTransaction.LastWrite(list), kind);
    }

    Marker? ReadMarker(RegistryTransaction tx)
    {
        using var metadata = tx.Open(root, receiptPath);
        if (metadata?.GetValue(MarkerValue) is not string json) return null;
        try { return JsonSerializer.Deserialize<Marker>(json); }
        catch (JsonException) { throw new IOException("Invalid policy receipt."); }
    }

    static void CheckAddress(HelperPolicyAddress address)
    {
        if (address.Setting != Setting || !StorageTarget.IsExactStorageInstance(address.Target))
            throw new IOException("Unsupported policy address.");
    }
}
