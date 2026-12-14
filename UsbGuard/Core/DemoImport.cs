namespace UsbGuard.Core;

public sealed record DemoResult(DemoFixtureId FixtureId, string? InputHash, string? OutputHash, string Reason)
{
    public string Name => DemoFixtures.Get(FixtureId).Name;
    public bool CanOpen => OutputHash is not null;
}

public sealed record DemoOrigin(bool Simulated, Guid? AttachmentId = null, DecisionReason? DeviceDecision = null);

public sealed record DemoRun(Guid Id, IReadOnlyList<DemoResult> Results, DemoOrigin? Origin = null);

public sealed class DemoImport(DemoRepository repository,
    Func<DemoFixture, byte[], CancellationToken, Task<byte[]>> runWorker, params IScanEngine[] scanEngines)
{
    readonly IScanEngine[] engines = scanEngines.Length == 0 ? [new FixtureScanEngine()] : [..scanEngines];
    readonly VirusTotalLookup? virusTotal;

    public DemoImport(DemoRepository repository, Func<DemoFixture, byte[], CancellationToken, Task<byte[]>> runWorker)
        : this(repository, runWorker, new FixtureScanEngine()) { }

    public DemoImport(DemoRepository repository, Func<DemoFixture, byte[], CancellationToken, Task<byte[]>> runWorker,
        VirusTotalLookup? virusTotal, params IScanEngine[] scanEngines)
        : this(repository, runWorker, scanEngines) => this.virusTotal = virusTotal;

    public async Task<DemoRun> RunAsync(IEnumerable<DemoFixtureId> selection, CancellationToken cancel, DemoOrigin? origin = null)
    {
        if (origin is { Simulated: false })
            throw new ArgumentException("Tệp mẫu đi kèm phải được ghi là USB mô phỏng.", nameof(origin));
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
            var run = new DemoRun(id, results, origin ?? new DemoOrigin(Simulated: true));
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
        var input = new ScanInput(fixture.Id, fixture.InputHash, snapshot);
        var results = new List<string>(engines.Length);
        string AuditedReason(string reason) => $"{reason} [{string.Join("; ", results)}]";
        foreach (var engine in engines)
        {
            var scan = await ScanAsync(engine, input, cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            results.Add($"{engine.Name}: {scan.Status}");
            if (scan.Status != ScanStatus.NoDetection)
                return new(fixture.Id, fixture.InputHash, null,
                    AuditedReason(scan.Detail ?? "Engine không xác nhận tệp đủ điều kiện xử lý."));
        }

        if (virusTotal is not null)
        {
            var lookup = await virusTotal.LookupAsync(input.Sha256, cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            string status = $"{VirusTotalLookup.Name}: {lookup.Status}";
            if (lookup.Status == ScanStatus.Detected)
            {
                results.Add(status);
                return new(fixture.Id, input.Sha256, null, AuditedReason(lookup.Detail!));
            }
            results.Add(lookup.Detail is null ? status : $"{status} ({lookup.Detail})");
        }

        byte[] output;
        try
        {
            byte[] pixels = await runWorker(fixture, snapshot, cancel).ConfigureAwait(false);
            output = DemoFixtures.EncodeVerified(fixture, pixels);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return new(fixture.Id, fixture.InputHash, null, AuditedReason("Worker vượt thời gian cho phép."));
        }
        catch (OfficeFormatException ex)
        {
            return new(fixture.Id, fixture.InputHash, null, AuditedReason(ex.Message));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.ComponentModel.Win32Exception)
        {
            return new(fixture.Id, fixture.InputHash, null, AuditedReason("Worker lỗi hoặc kết quả khác mẫu đã duyệt."));
        }

        string path = Path.Combine(staging, fixture.Name);
        string expectedHash = DemoFixtureManifest.Hash(output);
        await File.WriteAllBytesAsync(path, output, cancel).ConfigureAwait(false);
        repository.ReadVerified(path, fixture.Id, expectedHash);
        string reason = fixture.Id switch
        {
            DemoFixtureId.RasterPdf => "PDF đã dựng lại từ ảnh của hai trang.",
            DemoFixtureId.PlainDocx => "DOCX đã được tạo lại từ các đoạn văn bản.",
            DemoFixtureId.ValuesXlsx => "XLSX đã được tạo lại từ các ô văn bản và số.",
            DemoFixtureId.TextPptx => "PPTX đã được tạo lại từ hai hộp văn bản.",
            _ => "PNG đã tạo lại và xác minh điểm ảnh."
        };
        return new(fixture.Id, fixture.InputHash, expectedHash, AuditedReason(reason));
    }

    static async Task<ScanOutcome> ScanAsync(IScanEngine scanEngine, ScanInput input, CancellationToken cancel)
    {
        try
        {
            return await scanEngine.ScanAsync(input, cancel).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return new(ScanStatus.TimedOut);
        }
        catch (UnauthorizedAccessException)
        {
            return new(ScanStatus.Unavailable);
        }
        catch (IOException)
        {
            return new(ScanStatus.Error);
        }
    }
}
