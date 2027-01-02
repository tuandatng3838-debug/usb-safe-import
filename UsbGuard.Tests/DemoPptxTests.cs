using System.IO.Compression;
using System.Text;
using UsbGuard.Core;
using UsbGuard.Worker;
using Xunit;

namespace UsbGuard.Tests;

public sealed class DemoPptxTests : IDisposable
{
    const string Content = "USB Safe Import mẫu PPTX\nHai hộp văn bản tiếng Việt & số 2.";
    readonly string root = Path.Combine(Path.GetTempPath(), "UsbGuard-pptx-test-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task TextBoxesAreRebuiltInOrderAndAuditedBeforeSharing()
    {
        using var repo = new DemoRepository(root, Path.Combine(root, "audit.db"));
        var import = new DemoImport(repo, (_, input, _) => Task.FromResult(LabPptxReader.Extract(input)));
        var run = await import.RunAsync([DemoFixtureId.TextPptx], CancellationToken.None);
        var result = Assert.Single(repo.ReadReport(run.Id).Files).Result;
        Assert.True(result.CanOpen);
        Assert.NotEqual(result.InputHash, result.OutputHash);
        var view = repo.PrepareView(repo.Reload(run.Id));
        string path = Assert.Single(Directory.GetFiles(view.SharePath));
        Assert.Equal("text-slide.pptx", Path.GetFileName(path));
        byte[] output = File.ReadAllBytes(path);
        Assert.Equal(Content, Encoding.UTF8.GetString(LabPptxReader.Extract(output)));
        Assert.Equal(result.OutputHash, DemoFixtureManifest.Hash(output));
        Assert.True(repo.VerifyAudit().Valid);
        Assert.Contains("<Networking>Disable</Networking>", SandboxLauncher.BuildConfiguration(view.SharePath, view.Fixtures));
    }

    [Fact]
    public async Task AdditionalSlideElementsAreRejected()
    {
        var fixture = DemoFixtures.Get(DemoFixtureId.TextPptx);
        using var buffer = new MemoryStream();
        buffer.Write(await DemoFixtures.ReadAsync(fixture, CancellationToken.None));
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            var existing = archive.GetEntry("ppt/slides/slide1.xml")!;
            string xml;
            using (var reader = new StreamReader(existing.Open())) xml = reader.ReadToEnd();
            existing.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("ppt/slides/slide1.xml").Open());
            Assert.Contains("</p:sld>", xml);
            writer.Write(xml.Replace("</p:sld>", "<p:extLst/></p:sld>", StringComparison.Ordinal));
        }
        Assert.Equal(OfficeFailure.Unsupported,
            Assert.Throws<OfficeFormatException>(() => LabPptxReader.Extract(buffer.ToArray())).Failure);
    }

    [Fact]
    public async Task ValidButAlteredWorkerTextCannotProduceAPresentation()
    {
        using var repo = new DemoRepository(root, Path.Combine(root, "audit.db"));
        var import = new DemoImport(repo, (_, _, _) => Task.FromResult(Encoding.UTF8.GetBytes(Content[..^1])));
        var run = await import.RunAsync([DemoFixtureId.TextPptx], CancellationToken.None);
        Assert.False(Assert.Single(repo.Reload(run.Id).Results).CanOpen);
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "published", run.Id.ToString("N"))));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
