using System.Text.RegularExpressions;

namespace UsbGuard.Helper;

internal static partial class StorageTarget
{
    // Restrict the first Windows backend to disk-class USBSTOR instance IDs.
    // Approval still requires an exact match in the administrator-owned baseline.
    [GeneratedRegex(@"^USBSTOR\\DISK&VEN_[A-Z0-9_ .-]+&PROD_[A-Z0-9_ .-]+&REV_[A-Z0-9_. -]*\\[A-Z0-9&_.-]+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InstancePattern();

    public static bool IsExactStorageInstance(string? target) =>
        target is { Length: > 0 and < 200 } && InstancePattern().IsMatch(target);
}
