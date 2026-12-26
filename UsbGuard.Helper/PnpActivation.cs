using System.Diagnostics;
using Microsoft.Win32;
using UsbGuard.Core.Helper;

namespace UsbGuard.Helper;

internal static class PnpActivation
{
    public static async Task<string> RefreshApprovedDiskAsync(string target, HelperOperation operation)
    {
        // Device removal acts only after the policy transaction was confirmed and
        // an explicit administrator warning was accepted. Never use /force or /reboot.
        if (!StorageTarget.IsExactStorageInstance(target))
            return "PnP: thiết bị ngoài phạm vi hỗ trợ.";
        bool apply = operation == HelperOperation.Apply;
        if (apply && !HelperConfiguration.IsPresentStorageTarget(target))
            return "PnP: thiết bị đã rời hoặc không còn đủ điều kiện. Gắn lại để kiểm tra policy.";
        if (!apply && HelperConfiguration.PnpProblem(target) is not (1 or 28))
            return "PnP: gắn lại thiết bị để kiểm tra trạng thái sau hoàn tác.";
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        var backend = new WindowsDevicePolicyBackend(root, WindowsDevicePolicyBackend.PolicyPath, WindowsDevicePolicyBackend.ReceiptPath);
        var state = backend.Read(new(target, WindowsDevicePolicyBackend.Setting));
        if (state.Receipt is null || state.Value != (apply ? WindowsDevicePolicyBackend.Denied : HelperPolicyValue.Absent))
            return "PnP: policy đã thay đổi. Dừng thao tác gỡ thiết bị.";

        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "pnputil.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.ArgumentList.Add("/remove-device");
        info.ArgumentList.Add(target);
        using var process = Process.Start(info) ?? throw new IOException("Cannot start PnPUtil.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            string details = (await stdout.ConfigureAwait(false)) + (await stderr.ConfigureAwait(false));
            return $"PnPUtil exit={process.ExitCode}. {details.Trim()}";
        }
        catch (OperationCanceledException)
        {
            return "PnP: hết thời gian chờ. Kiểm tra trạng thái Windows trước khi thử lại.";
        }
    }
}
