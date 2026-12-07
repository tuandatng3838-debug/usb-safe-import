using System.Diagnostics;
using System.Security;

namespace UsbGuard.Core;

/// <summary>Lớp 3: mở thư mục file sạch trong Windows Sandbox (không mạng, chỉ đọc).</summary>
public static class SandboxLauncher
{
    private static string Executable =>
        Path.Combine(Environment.SystemDirectory, "WindowsSandbox.exe");

    public static bool IsAvailable =>
        File.Exists(Executable);

    public static void Launch(string cleanFolder)
    {
        if (!IsAvailable) throw new InvalidOperationException("Windows Sandbox chưa khả dụng.");
        if (!Directory.Exists(cleanFolder)) throw new DirectoryNotFoundException("Không có thư mục để xem.");

        string host = SecurityElement.Escape(cleanFolder);
        string wsb = $@"<Configuration>
  <VGpu>Disable</VGpu>
  <Networking>Disable</Networking>
  <AudioInput>Disable</AudioInput>
  <VideoInput>Disable</VideoInput>
  <PrinterRedirection>Disable</PrinterRedirection>
  <ClipboardRedirection>Disable</ClipboardRedirection>
  <ProtectedClient>Enable</ProtectedClient>
  <MappedFolders>
    <MappedFolder>
      <HostFolder>{host}</HostFolder>
      <SandboxFolder>C:\Users\WDAGUtilityAccount\Desktop\Clean</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
  </MappedFolders>
  <LogonCommand>
    <Command>explorer.exe C:\Users\WDAGUtilityAccount\Desktop\Clean</Command>
  </LogonCommand>
</Configuration>";
        string path = Path.Combine(AppPaths.Root, $"session-{Guid.NewGuid():N}.wsb");
        File.WriteAllText(path, wsb);
        var start = new ProcessStartInfo(Executable) { UseShellExecute = false };
        start.ArgumentList.Add(path);
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("Không gửi được yêu cầu mở Windows Sandbox.");
    }
}
