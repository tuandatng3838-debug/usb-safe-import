using System.IO.Compression;
using System.Text;
using UsbGuard.Core;
using UsbGuard.Worker;
using Xunit;

namespace UsbGuard.Tests;

public sealed class DemoXlsxTests : IDisposable
{
    const string Content = "Hạng mục\tSố lượng\nUSB mẫu\t3.5";
    readonly string root = Path.Combine(Path.GetTempPath(), "UsbGuard-xlsx-test-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task TextAndNumberAreRebuiltAndAuditedBeforeSharing()
    {
        using var repo = new DemoRepository(root, Path.Combine(root, "audit.db"));
        var import = new DemoImport(repo, (_, input, _) => Task.FromResult(LabXlsxReader.Extract(input)));
        var run = await import.RunAsync([DemoFixtureId.ValuesXlsx], CancellationToken.None);
        var result = Assert.Single(repo.ReadReport(run.Id).Files).Result;
        Assert.True(result.CanOpen);
        Assert.NotEqual(result.InputHash, result.OutputHash);
        var view = repo.PrepareView(repo.Reload(run.Id));
        string path = Assert.Single(Directory.GetFiles(view.SharePath));
        Assert.Equal("values-sample.xlsx", Path.GetFileName(path));
        byte[] output = File.ReadAllBytes(path);
        Assert.Equal(Content, Encoding.UTF8.GetString(LabXlsxReader.Extract(output)));
        Assert.Equal(result.OutputHash, DemoFixtureManifest.Hash(output));
        Assert.True(repo.VerifyAudit().Valid);
        Assert.Contains("<Networking>Disable</Networking>", SandboxLauncher.BuildConfiguration(view.SharePath, view.Fixtures));
    }

    [Fact]
    public async Task FormulaIsRejectedEvenWithItsExpectedCachedNumber()
    {
        var fixture = DemoFixtures.Get(DemoFixtureId.ValuesXlsx);
        using var buffer = new MemoryStream();
        buffer.Write(await DemoFixtures.ReadAsync(fixture, CancellationToken.None));
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            var existing = archive.GetEntry("xl/worksheets/sheet1.xml")!;
            string xml;
            using (var reader = new StreamReader(existing.Open())) xml = reader.ReadToEnd();
            existing.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("xl/worksheets/sheet1.xml").Open());
            Assert.Contains("<s:v>3.5</s:v>", xml);
            writer.Write(xml.Replace("<s:v>3.5</s:v>", "<s:f>1+2.5</s:f><s:v>3.5</s:v>", StringComparison.Ordinal));
        }
        Assert.Equal(OfficeFailure.Unsupported,
            Assert.Throws<OfficeFormatException>(() => LabXlsxReader.Extract(buffer.ToArray())).Failure);
    }

    [Fact]
    public async Task ValidButAlteredWorkerTextCannotProduceAWorkbook()
    {
        using var repo = new DemoRepository(root, Path.Combine(root, "audit.db"));
        var import = new DemoImport(repo, (_, _, _) => Task.FromResult(Encoding.UTF8.GetBytes(Content[..^1])));
        var run = await import.RunAsync([DemoFixtureId.ValuesXlsx], CancellationToken.None);
        Assert.False(Assert.Single(repo.Reload(run.Id).Results).CanOpen);
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "published", run.Id.ToString("N"))));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
