using System.Security.Cryptography;
using System.Text;

namespace UsbGuard.Core;

public sealed record DeviceSnapshot(
    Guid SessionId, string PnpInstanceId, string? VendorId, string? ProductId,
    string? Serial, string? VolumeRoot, bool VolumeReadable, string? VolumeId = null)
{
    public string? IdentityKey => DevicePolicy.IdentityKey(VendorId, ProductId, Serial);
}

public enum ImportAction { Block, Allow, Reject }

public enum DecisionReason
{
    NoReadableVolume, UnknownDevice, AllowedOnce, Remembered,
    RejectionRequested, ProtectedDevice, MissingWindowsTarget
}

public sealed record PolicySnapshot(bool Remembered, Guid? AllowedSession,
    bool RequestWindowsRejection = false, bool ProtectedBaseline = false);

public sealed record DeviceDecision(ImportAction Action, DecisionReason Reason, string? WindowsTarget = null);

public static class DevicePolicy
{
    public static string? IdentityKey(string? vendorId, string? productId, string? serial)
    {
        static bool ValidId(string? id) => id is { Length: 4 } && id.All(Uri.IsHexDigit);
        if (!ValidId(vendorId) || !ValidId(productId) || string.IsNullOrWhiteSpace(serial))
            return null;

        string identity = vendorId!.ToUpperInvariant() + productId!.ToUpperInvariant() + serial.Trim();
        return "v2:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    public static DeviceDecision Evaluate(DeviceSnapshot device, PolicySnapshot policy)
    {
        if (policy.RequestWindowsRejection)
        {
            if (policy.ProtectedBaseline)
                return new(ImportAction.Block, DecisionReason.ProtectedDevice);
            if (string.IsNullOrWhiteSpace(device.PnpInstanceId))
                return new(ImportAction.Block, DecisionReason.MissingWindowsTarget);
            return new(ImportAction.Reject, DecisionReason.RejectionRequested, device.PnpInstanceId);
        }
        if (!device.VolumeReadable || string.IsNullOrWhiteSpace(device.VolumeRoot) || device.SessionId == Guid.Empty)
            return new(ImportAction.Block, DecisionReason.NoReadableVolume);
        if (policy.AllowedSession == device.SessionId)
            return new(ImportAction.Allow, DecisionReason.AllowedOnce);
        if (device.IdentityKey is not null && policy.Remembered)
            return new(ImportAction.Allow, DecisionReason.Remembered);
        return new(ImportAction.Block, DecisionReason.UnknownDevice);
    }
}
