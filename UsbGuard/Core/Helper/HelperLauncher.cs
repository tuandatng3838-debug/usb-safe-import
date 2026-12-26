using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

namespace UsbGuard.Core.Helper;

internal static class HelperLauncher
{
    public static string InstalledExecutable => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "UsbGuard Helper", "UsbGuard.Helper.exe");

    public static async Task<string> LaunchAsync(string? target)
    {
        string path = InstalledExecutable;
        if (!File.Exists(path)) return "Helper chưa được cài đặt bởi quản trị viên.";
        using var identity = WindowsIdentity.GetCurrent();
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(identity.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        string name = HelperIpc.NewPipeName();
        using var pipe = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, 1024, 1024, security);
        using var process = Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = Path.GetDirectoryName(path)!,
            Arguments = name
        });
        if (process is null) return "Không thể mở Helper.";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await pipe.WaitForConnectionAsync(timeout.Token);
        if (HelperIpc.ClientProcessId(pipe) != process.Id)
            throw new IOException("Unexpected Helper connection.");
        await HelperIpc.WriteAsync(pipe, target ?? "", timeout.Token);
        return await HelperIpc.ReadAsync(pipe, timeout.Token) switch
        {
            "ready" => "Đã mở Helper quản trị chính sách Windows.",
            "cross-account" => "Helper từ chối nâng quyền khác tài khoản.",
            _ => "Helper từ chối yêu cầu."
        };
    }
}
