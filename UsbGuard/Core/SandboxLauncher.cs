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
        string office = fixtures.Any(id => DemoFixtures.Get(id).IsOffice) ? OfficePreviewScript : "";
        string script = $$"""
            Add-Type -AssemblyName System.Windows.Forms
            Add-Type -AssemblyName System.Drawing
            {{office}}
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
                    $extension = [System.IO.Path]::GetExtension($path)
                    if ($extension -in @('.docx', '.xlsx', '.pptx')) {
                        $preview = New-Object System.Windows.Forms.TextBox
                        $preview.Dock = 'Fill'
                        $preview.Multiline = $true
                        $preview.ReadOnly = $true
                        $preview.ScrollBars = 'Vertical'
                        $format = $extension.Substring(1).ToUpperInvariant()
                        $preview.AccessibleName = "Rebuilt $format preview"
                        try {
                            $preview.Lines = @(Read-RebuiltOfficePreview $path)
                        } catch { $preview.Text = "Could not display this $format." }
                        $page.Controls.Add($preview)
                        $tabs.TabPages.Add($page)
                        continue
                    }
                    if ($extension -eq '.pdf') {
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

    static string OfficePreviewScript => $$"""
        function Read-RebuiltOfficePreview($path) {
            $extension = [IO.Path]::GetExtension($path)
            switch ($extension) {
                '.docx' {
                    $partName = '{{DemoDocxText.DocumentPath}}'
                    $pin = '{{DemoFixtureManifest.DocxTextHash}}'
                }
                '.xlsx' {
                    $partName = '{{DemoXlsx.WorksheetPath}}'
                    $pin = '{{DemoFixtureManifest.XlsxValuesHash}}'
                }
                '.pptx' {
                    $partName = '{{DemoPptx.SlidePath}}'
                    $pin = '{{DemoFixtureManifest.PptxTextHash}}'
                }
                default { throw 'Unsupported Office preview' }
            }
            Add-Type -AssemblyName System.IO.Compression -ErrorAction Stop
            $file = [IO.File]::OpenRead($path)
            try {
                if ($file.Length -gt {{DemoOfficePackage.MaxBytes}}) { throw 'Office package too large' }
                $zip = [IO.Compression.ZipArchive]::new($file, [IO.Compression.ZipArchiveMode]::Read, $true)
                try {
                    $part = $zip.GetEntry($partName)
                    if ($null -eq $part -or $part.Length -gt {{DemoOfficePackage.MaxBytes}}) { throw 'Invalid Office part' }
                    $settings = [Xml.XmlReaderSettings]::new()
                    $settings.DtdProcessing = 'Prohibit'
                    $settings.XmlResolver = $null
                    $settings.MaxCharactersInDocument = {{DemoOfficePackage.MaxBytes}}
                    $settings.CloseInput = $true
                    $reader = [Xml.XmlReader]::Create($part.Open(), $settings)
                    try {
                        $document = [Xml.XmlDocument]::new()
                        $document.XmlResolver = $null
                        $document.Load($reader)
                    } finally { $reader.Dispose() }
                } finally { $zip.Dispose() }
            } finally { $file.Dispose() }

            $ns = [Xml.XmlNamespaceManager]::new($document.NameTable)
            switch ($extension) {
                '.docx' {
                    $ns.AddNamespace('w', '{{DemoDocxText.Word}}')
                    $lines = @($document.SelectNodes('/w:document/w:body/w:p/w:r/w:t', $ns) |
                        ForEach-Object { $_.InnerText })
                }
                '.xlsx' {
                    $ns.AddNamespace('s', '{{DemoXlsx.Spreadsheet}}')
                    $rows = '/s:worksheet/s:sheetData/s:row'
                    $cells = @(
                        "$rows[@r='1']/s:c[@r='A1' and @t='inlineStr']/s:is/s:t"
                        "$rows[@r='1']/s:c[@r='B1' and @t='inlineStr']/s:is/s:t"
                        "$rows[@r='2']/s:c[@r='A2' and @t='inlineStr']/s:is/s:t"
                        "$rows[@r='2']/s:c[@r='B2' and @t='n']/s:v"
                    )
                    $values = @(foreach ($cell in $cells) {
                        $nodes = $document.SelectNodes($cell, $ns)
                        if ($nodes.Count -ne 1 -or $nodes[0].InnerText -match '[\p{Cc}]') { throw 'Invalid workbook cell' }
                        $nodes[0].InnerText
                    })
                    $lines = @(
                        ($values[0..1] -join "`t")
                        ($values[2..3] -join "`t")
                    )
                }
                '.pptx' {
                    $ns.AddNamespace('p', '{{DemoPptx.Presentation}}')
                    $ns.AddNamespace('a', '{{DemoPptx.Drawing}}')
                    $boxes = "/p:sld/p:cSld/p:spTree/p:sp[p:nvSpPr/p:cNvSpPr/@txBox='1']/p:txBody/a:p/a:r/a:t"
                    $lines = @($document.SelectNodes($boxes, $ns) | ForEach-Object { $_.InnerText })
                    if ($lines.Count -ne 2) { throw 'Invalid slide text' }
                }
            }
            $bytes = [Text.Encoding]::UTF8.GetBytes(($lines -join "`n"))
            if ($bytes.Length -gt {{DemoOfficePackage.MaxPayload}}) { throw 'Office text exceeds quota' }
            $sha = [Security.Cryptography.SHA256]::Create()
            try { $hash = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '') }
            finally { $sha.Dispose() }
            if ($hash -ne $pin) { throw 'Unexpected Office text' }
            $lines
        }
        """;
}
