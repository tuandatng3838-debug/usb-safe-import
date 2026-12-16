using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using UsbGuard.Core;
using UsbGuard.Worker;
using Xunit;

namespace UsbGuard.Tests;

public class SandboxOfficePreviewTests
{
    static readonly DemoFixtureId[] OfficeFixtures =
        [DemoFixtureId.PlainDocx, DemoFixtureId.ValuesXlsx, DemoFixtureId.TextPptx];

    [Fact]
    public void OfficeTabsUseTheReadOnlyOfflineViewer()
    {
        var config = XDocument.Parse(SandboxLauncher.BuildConfiguration(Path.GetTempPath(),
            [DemoFixtureId.RasterPdf, .. OfficeFixtures]));
        string command = Assert.Single(config.Descendants("Command")).Value;
        Assert.True(command.Length < 32767);
        string script = Decode(command);
        Assert.Contains("if ($extension -in @('.docx', '.xlsx', '.pptx'))", script);
        Assert.Contains("$preview.ReadOnly = $true", script);
        Assert.Contains("$preview.Lines = @(Read-RebuiltOfficePreview $path)", script);
        Assert.Contains("if ($extension -eq '.pdf')", script);
        Assert.Equal("Disable", (string?)config.Root!.Element("Networking"));
        Assert.Equal("Disable", (string?)config.Root.Element("ClipboardRedirection"));
        Assert.Equal("true", (string?)Assert.Single(config.Descendants("MappedFolder")).Element("ReadOnly"));
    }

    [Fact]
    public async Task SelectingEveryEmbeddedFixtureSharesOnlyTheSixApprovedOutputs()
    {
        var root = Directory.CreateTempSubdirectory("UsbGuard-preview-batch-");
        try
        {
            using var repository = new DemoRepository(root.FullName, Path.Combine(root.FullName, "audit.db"));
            var import = new DemoImport(repository, (fixture, input, _) => Task.FromResult(fixture.Id switch
            {
                DemoFixtureId.PlainDocx => LabDocxReader.Extract(input),
                DemoFixtureId.ValuesXlsx => LabXlsxReader.Extract(input),
                DemoFixtureId.TextPptx => LabPptxReader.Extract(input),
                DemoFixtureId.RasterPdf => new byte[DemoFixtureManifest.PdfPayloadLength],
                _ => DemoFixtureTests.InflatePixels(input)
            }));
            var origin = new DemoOrigin(true, Guid.NewGuid(), DecisionReason.AllowedOnce);
            var run = await import.RunSimulatedAsync(Enum.GetValues<DemoFixtureId>(), origin, static () => true,
                CancellationToken.None);

            Assert.Equal(DemoFixtureId.TextFake, Assert.Single(run.Results, result => !result.CanOpen).FixtureId);
            var lease = repository.PrepareView(run);
            Assert.Equal(6, lease.Fixtures.Count);
            Assert.Equal(6, Directory.GetFiles(lease.SharePath).Length);
            var config = XDocument.Parse(SandboxLauncher.BuildConfiguration(lease.SharePath, lease.Fixtures));
            var script = Decode(Assert.Single(config.Descendants("Command")).Value);
            Assert.All(lease.Fixtures, id => Assert.Contains(DemoFixtureManifest.Get(id).Name, script));
            Assert.DoesNotContain("text-fake.png", script);
        }
        finally { root.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(DemoFixtureId.PlainDocx, DemoDocxText.DocumentPath, "USB Safe Import",
        "USB Safe Import mẫu DOCX\nNội dung văn bản vô hại & dễ đối chiếu.")]
    [InlineData(DemoFixtureId.ValuesXlsx, DemoXlsx.WorksheetPath, "3.5",
        "Hạng mục\tSố lượng\nUSB mẫu\t3.5")]
    [InlineData(DemoFixtureId.TextPptx, DemoPptx.SlidePath, "USB Safe Import",
        "USB Safe Import mẫu PPTX\nHai hộp văn bản tiếng Việt & số 2.")]
    public async Task WindowsPowerShellDisplaysPinnedOfficeTextAndRejectsChangedContent(
        DemoFixtureId id, string partName, string original, string expected)
    {
        if (!OperatingSystem.IsWindows()) return;

        var root = Directory.CreateTempSubdirectory("UsbGuard-preview-test-");
        try
        {
            var fixture = DemoFixtures.Get(id);
            byte[] input = await DemoFixtures.ReadAsync(fixture, CancellationToken.None);
            byte[] payload = id switch
            {
                DemoFixtureId.PlainDocx => LabDocxReader.Extract(input),
                DemoFixtureId.ValuesXlsx => LabXlsxReader.Extract(input),
                DemoFixtureId.TextPptx => LabPptxReader.Extract(input),
                _ => throw new ArgumentOutOfRangeException(nameof(id))
            };
            string approved = Path.Combine(root.FullName, fixture.Name);
            await File.WriteAllBytesAsync(approved, DemoFixtures.EncodeVerified(fixture, payload));
            string changed = Path.Combine(root.CreateSubdirectory("changed").FullName, fixture.Name);
            File.Copy(approved, changed);
            using (var zip = ZipFile.Open(changed, ZipArchiveMode.Update))
            {
                var old = Assert.IsType<ZipArchiveEntry>(zip.GetEntry(partName));
                string xml;
                using (var reader = new StreamReader(old.Open())) xml = reader.ReadToEnd();
                Assert.Contains(original, xml);
                old.Delete();
                using var writer = new StreamWriter(zip.CreateEntry(partName).Open());
                writer.Write(xml.Replace(original, "changed", StringComparison.Ordinal));
            }

            var config = XDocument.Parse(SandboxLauncher.BuildConfiguration(root.FullName, OfficeFixtures));
            string script = Path.Combine(root.FullName, "guest.ps1");
            await File.WriteAllTextAsync(script, Decode(Assert.Single(config.Descendants("Command")).Value), Encoding.Unicode);
            Assert.Equal(expected, await RunGuestReaderAsync(script, approved, changed));
        }
        finally { root.Delete(recursive: true); }
    }

    static string Decode(string command) => Encoding.Unicode.GetString(Convert.FromBase64String(command.Split(' ')[^1]));

    static async Task<string> RunGuestReaderAsync(string path, string approved, string changed)
    {
        const string test = """
            $ErrorActionPreference = 'Stop'
            [Console]::OutputEncoding = [Text.Encoding]::UTF8
            $tokens = $null
            $errors = $null
            $ast = [System.Management.Automation.Language.Parser]::ParseFile(
                $env:USB_PREVIEW_SCRIPT, [ref]$tokens, [ref]$errors)
            if ($errors.Count -ne 0) { throw ($errors -join [Environment]::NewLine) }
            $reader = $ast.Find({
                param($node)
                $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
                    $node.Name -eq 'Read-RebuiltOfficePreview'
            }, $false)
            . ([scriptblock]::Create($reader.Extent.Text))
            $display = @(Read-RebuiltOfficePreview $env:USB_PREVIEW_APPROVED)
            try {
                $null = Read-RebuiltOfficePreview $env:USB_PREVIEW_CHANGED
            } catch {
                if ($_.Exception.Message -ne 'Unexpected Office text') { throw }
                [Console]::Write(($display -join "`n"))
                exit 0
            }
            throw 'Changed Office text was displayed'
            """;
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-EncodedCommand");
        start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(test)));
        start.Environment["USB_PREVIEW_SCRIPT"] = path;
        start.Environment["USB_PREVIEW_APPROVED"] = approved;
        start.Environment["USB_PREVIEW_CHANGED"] = changed;
        using var process = Process.Start(start) ?? throw new IOException("Could not start Windows PowerShell.");
        // A cold Windows PowerShell startup and assembly load on the hosted runner can exceed 15 seconds.
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
        var error = process.StandardError.ReadToEndAsync(deadline.Token);
        try { await process.WaitForExitAsync(deadline.Token); }
        finally { if (!process.HasExited) process.Kill(); }
        Assert.True(process.ExitCode == 0, await error);
        return await output;
    }
}
