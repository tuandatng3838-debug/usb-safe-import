using System.Diagnostics;
using System.Security;
using System.Text;

namespace UsbGuard.Core;

/// <summary>Lớp 3: mở thư mục file sạch trong Windows Sandbox (không mạng, chỉ đọc).</summary>
public static class SandboxLauncher
{
    const string GuestFolder = @"C:\Users\WDAGUtilityAccount\Desktop\Clean";

    private static string Executable =>
        Path.Combine(Environment.SystemDirectory, "WindowsSandbox.exe");

    public static bool IsAvailable =>
        File.Exists(Executable);

    internal static async Task<SandboxSessionState> LaunchWhenIdleAsync(DemoLease lease, CancellationToken cancel)
    {
        var state = await SandboxSessionProbe.CheckAsync().ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        if (state != SandboxSessionState.NoRunning) return state;
        if (!IsAvailable) throw new InvalidOperationException("Windows Sandbox chưa khả dụng.");
        if (!Directory.Exists(lease.SharePath)) throw new DirectoryNotFoundException("Không có thư mục để xem.");
        File.WriteAllText(lease.ConfigPath, BuildConfiguration(lease.SharePath, lease.Fixtures));
        var start = new ProcessStartInfo(Executable) { UseShellExecute = false };
        start.ArgumentList.Add(lease.ConfigPath);
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("Không gửi được yêu cầu mở Windows Sandbox.");
        return SandboxSessionState.NoRunning;
    }

    public static string BuildConfiguration(string cleanFolder, IReadOnlyList<DemoFixtureId> fixtures)
    {
        if (fixtures.Count is < 1 or > 6 || fixtures.Count != fixtures.Distinct().Count() ||
            fixtures.Any(id => id is not (DemoFixtureId.GoldCircle or DemoFixtureId.GreenSquare or DemoFixtureId.RasterPdf or DemoFixtureId.PlainDocx or DemoFixtureId.ValuesXlsx or DemoFixtureId.TextPptx)))
            throw new InvalidDataException("Nhóm tệp mở trong Windows Sandbox không hợp lệ.");
        string host = SecurityElement.Escape(Path.GetFullPath(cleanFolder));
        string list = string.Join(", ", fixtures.Select(id => $"'{GuestFolder}\\{DemoFixtures.Get(id).Name}'"));
        string script = $$"""
            Add-Type -AssemblyName System.Windows.Forms
            Add-Type -AssemblyName System.Drawing
            [System.Windows.Forms.Application]::EnableVisualStyles()
            $form = New-Object System.Windows.Forms.Form
            $form.Text = 'USB Guard - Windows Sandbox'
            $form.Width = 620
            $form.Height = 480
            $tabs = New-Object System.Windows.Forms.TabControl
            $tabs.Dock = 'Fill'
            $images = @()
            try {
                foreach ($path in @({{list}})) {
                    $page = New-Object System.Windows.Forms.TabPage
                    $page.Text = [System.IO.Path]::GetFileName($path)
                    if ([System.IO.Path]::GetExtension($path) -in @('.pdf', '.docx', '.xlsx', '.pptx')) {
                        $open = New-Object System.Windows.Forms.Button
                        $open.Text = 'Open in the Sandbox viewer'
                        $open.AutoSize = $true
                        $open.Tag = $path
                        $open.Add_Click({ param($sender, $eventArgs)
                            try { Start-Process -FilePath $sender.Tag -ErrorAction Stop } catch {
                                [void][System.Windows.Forms.MessageBox]::Show('The Sandbox viewer could not start.')
                            }
                        })
                        $page.Controls.Add($open)
                        $tabs.TabPages.Add($page)
                        continue
                    }
                    try {
                        $image = [System.Drawing.Image]::FromFile($path)
                        $images += $image
                        $picture = New-Object System.Windows.Forms.PictureBox
                        $picture.Dock = 'Fill'
                        $picture.SizeMode = 'Zoom'
                        $picture.Image = $image
                        $page.Controls.Add($picture)
                    } catch {
                        $message = New-Object System.Windows.Forms.Label
                        $message.Text = 'Could not display this PNG.'
                        $message.Dock = 'Fill'
                        $page.Controls.Add($message)
                    }
                    $tabs.TabPages.Add($page)
                }
                $form.Controls.Add($tabs)
                [void]$form.ShowDialog()
            } finally {
                $form.Dispose()
                foreach ($image in $images) { $image.Dispose() }
            }
            """;
        string guestCommand = "powershell.exe -NoProfile -STA -EncodedCommand " +
            Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return $@"<Configuration>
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
      <SandboxFolder>{GuestFolder}</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
  </MappedFolders>
  <LogonCommand>
    <Command>{guestCommand}</Command>
  </LogonCommand>
</Configuration>";
    }
}
