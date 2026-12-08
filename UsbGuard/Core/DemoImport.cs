namespace UsbGuard.Core;

public sealed record DemoResult(DemoFixtureId FixtureId, string? InputHash, string? OutputHash, string Reason)
{
    public string Name => DemoFixtures.Get(FixtureId).Name;
    public bool CanOpen => OutputHash is not null;
}

public sealed record DemoRun(Guid Id, IReadOnlyList<DemoResult> Results);

public sealed class DemoImport(DemoRepository repository,
    Func<DemoFixture, byte[], CancellationToken, Task<byte[]>> runWorker)
{
    public async Task<DemoRun> RunAsync(IEnumerable<DemoFixtureId> selection, CancellationToken cancel)
    {
        var fixtures = selection.Distinct().Select(DemoFixtures.Get).ToArray();
        if (fixtures.Length == 0) throw new ArgumentException("Chọn ít nhất một tệp mẫu.", nameof(selection));
        var id = Guid.NewGuid();
        string staging = repository.CreateStaging(id);
        try
        {
            var results = new List<DemoResult>(fixtures.Length);
            foreach (var fixture in fixtures)
            {
                cancel.ThrowIfCancellationRequested();
                results.Add(await InspectAsync(fixture, staging, cancel).ConfigureAwait(false));
            }
            cancel.ThrowIfCancellationRequested();
            var run = new DemoRun(id, results);
            repository.Commit(run);
            return run;
        }
        finally
        {
            repository.DiscardStaging(id);
        }
    }

    async Task<DemoResult> InspectAsync(DemoFixture fixture, string staging, CancellationToken cancel)
    {
        byte[] snapshot;
        try
        {
            snapshot = await DemoFixtures.ReadAsync(fixture, cancel).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            return new(fixture.Id, null, null, "Tệp mẫu thiếu hoặc không khớp SHA-256.");
        }
        if (!DemoFixtures.IsPng(snapshot))
            return new(fixture.Id, fixture.InputHash, null, "Chữ ký PNG không hợp lệ.");

        byte[] output;
        try
        {
            byte[] pixels = await runWorker(fixture, snapshot, cancel).ConfigureAwait(false);
            output = DemoFixtures.EncodeVerified(fixture, pixels);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return new(fixture.Id, fixture.InputHash, null, "Worker vượt thời gian cho phép.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.ComponentModel.Win32Exception)
        {
            return new(fixture.Id, fixture.InputHash, null, "Worker lỗi hoặc kết quả khác mẫu đã duyệt.");
        }

        string path = Path.Combine(staging, fixture.Name);
        string expectedHash = DemoFixtureManifest.Hash(output);
        await File.WriteAllBytesAsync(path, output, cancel).ConfigureAwait(false);
        repository.ReadVerified(path, fixture.Id, expectedHash);
        return new(fixture.Id, fixture.InputHash, expectedHash, "PNG đã tạo lại và xác minh điểm ảnh.");
    }
}
