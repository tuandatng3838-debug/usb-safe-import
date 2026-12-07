using Microsoft.Win32;

namespace UsbGuard.Core;

/// <summary>Chính sách hệ thống (cần quyền Administrator).</summary>
public static class Policy
{
    const string StoragePolicy = @"SYSTEM\CurrentControlSet\Control\StorageDevicePolicies";
    const string ExplorerPolicy = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer";

    public static bool GetUsbWriteProtect()
    {
        using var k = Registry.LocalMachine.OpenSubKey(StoragePolicy);
        return Convert.ToInt32(k?.GetValue("WriteProtect") ?? 0) == 1;
    }

    /// <summary>Bật = mọi ổ USB mới cắm chỉ đọc. Áp dụng cho lần cắm sau.</summary>
    public static void SetUsbWriteProtect(bool on)
    {
        using var k = Registry.LocalMachine.CreateSubKey(StoragePolicy);
        k.SetValue("WriteProtect", on ? 1 : 0, RegistryValueKind.DWord);
    }

    public static bool GetAutoRunDisabled()
    {
        using var k = Registry.LocalMachine.OpenSubKey(ExplorerPolicy);
        return Convert.ToInt32(k?.GetValue("NoDriveTypeAutoRun") ?? 0) == 0xFF;
    }

    public static void SetAutoRunDisabled(bool on)
    {
        using var k = Registry.LocalMachine.CreateSubKey(ExplorerPolicy);
        if (on) k.SetValue("NoDriveTypeAutoRun", 0xFF, RegistryValueKind.DWord);
        else k.DeleteValue("NoDriveTypeAutoRun", false);
    }
}
