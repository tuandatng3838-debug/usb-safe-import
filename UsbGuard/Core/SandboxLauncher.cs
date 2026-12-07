using System.Diagnostics;
using System.Security;

namespace UsbGuard.Core;

/// <summary>Lớp 3: mở thư mục file sạch trong Windows Sandbox (không mạng, chỉ đọc).</summary>
public static class SandboxLauncher
{
    public static bool IsAvailable =>
        File.Exists(Path.Combine(Environment.SystemDirectory, "WindowsSandbox.exe"));

    public static void Launch(string cleanFolder)
    {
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
        string path = Path.Combine(AppPaths.Root, "session.wsb");
        File.WriteAllText(path, wsb);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
