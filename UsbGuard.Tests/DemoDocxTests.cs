using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using UsbGuard.Core;
using UsbGuard.Worker;
using Xunit;

namespace UsbGuard.Tests;

public sealed class DemoDocxTests : IDisposable
{
    const string Content = "USB Safe Import mẫu DOCX\nNội dung văn bản vô hại & dễ đối chiếu.";
    readonly string root = Path.Combine(Path.GetTempPath(), "UsbGuard-docx-test-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task DocxTextIsRebuiltAndAuditedBeforeSharing()
    {
        using var repo = new DemoRepository(root, Path.Combine(root, "audit.db"));
        var import = new DemoImport(repo, (_, input, _) => Task.FromResult(LabDocxReader.Extract(input)));
        var run = await import.RunAsync([DemoFixtureId.PlainDocx], CancellationToken.None);
        var item = Assert.Single(repo.ReadReport(run.Id).Files).Result;
        Assert.True(item.CanOpen);
        Assert.NotEqual(item.InputHash, item.OutputHash);
        var view = repo.PrepareView(repo.Reload(run.Id));
        string path = Assert.Single(Directory.GetFiles(view.SharePath));
        Assert.Equal("plain-sample.docx", Path.GetFileName(path));
        byte[] output = File.ReadAllBytes(path);
        Assert.Equal(Content, Encoding.UTF8.GetString(LabDocxReader.Extract(output)));
        Assert.Equal(item.OutputHash, DemoFixtureManifest.Hash(output));
        Assert.True(repo.VerifyAudit().Valid);
    }

    [Fact]
    public void DocxPreviewUsesTheGuestTextViewerAndKeepsTheShareReadOnly()
    {
        var config = XDocument.Parse(SandboxLauncher.BuildConfiguration(root, [DemoFixtureId.PlainDocx]));
        string command = Assert.Single(config.Descendants("Command")).Value;
        string script = Encoding.Unicode.GetString(Convert.FromBase64String(command.Split(' ')[^1]));
        Assert.Contains("plain-sample.docx", script);
        Assert.Contains("word/document.xml", script);
        Assert.Contains(DemoFixtureManifest.DocxTextHash, script);
        Assert.Contains("$preview.ReadOnly = $true", script);
        Assert.DoesNotContain("@('.pdf', '.docx'", script);
        Assert.Equal("Disable", (string?)config.Root!.Element("Networking"));
        Assert.Equal("true", (string?)Assert.Single(config.Descendants("MappedFolder")).Element("ReadOnly"));
    }

    [Fact]
    public async Task UnsupportedArchivePartIsRejected()
    {
        var fixture = DemoFixtures.Get(DemoFixtureId.PlainDocx);
        using var bytes = new MemoryStream();
        bytes.Write(await DemoFixtures.ReadAsync(fixture, CancellationToken.None));
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Update, leaveOpen: true))
        using (var part = zip.CreateEntry("word/comments.xml").Open())
            part.Write("<comments/>"u8);
        Assert.Equal(OfficeFailure.Unsupported, Assert.Throws<OfficeFormatException>(() => LabDocxReader.Extract(bytes.ToArray())).Failure);
    }

    [Fact]
    public void BrokenZipAndOleEnvelopeHaveDifferentOutcomes()
    {
        Assert.Equal(OfficeFailure.Invalid, Assert.Throws<OfficeFormatException>(() => LabDocxReader.Extract([0x50, 0x4B, 3, 4])).Failure);
        Assert.Equal(OfficeFailure.OleContainer, Assert.Throws<OfficeFormatException>(() =>
            LabDocxReader.Extract([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1])).Failure);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvalidOrIncompleteWorkerTextCannotProduceDocx(bool truncated)
    {
        using var repo = new DemoRepository(root, Path.Combine(root, "audit.db"));
        byte[] payload = truncated ? Encoding.UTF8.GetBytes(Content[..^1]) : [0xFF];
        var import = new DemoImport(repo, (_, _, _) => Task.FromResult(payload));
        var run = await import.RunAsync([DemoFixtureId.PlainDocx], CancellationToken.None);
        Assert.False(Assert.Single(repo.Reload(run.Id).Results).CanOpen);
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "published", run.Id.ToString("N"))));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
