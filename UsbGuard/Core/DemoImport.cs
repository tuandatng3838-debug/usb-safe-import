namespace UsbGuard.Core;

public sealed record DemoResult(DemoFixtureId FixtureId, string? InputHash, string? OutputHash, string Reason, string? InputName = null)
{
    internal const DemoFixtureId Unrecognized = (DemoFixtureId)(-1);
    public string Name => InputName ?? (FixtureId == Unrecognized ? "Tệp ngoài bộ mẫu" : DemoFixtures.Get(FixtureId).Name);
    public bool CanOpen => FixtureId != Unrecognized && OutputHash is not null;
}

public sealed record DemoOrigin(bool Simulated, Guid? AttachmentId = null, DecisionReason? DeviceDecision = null)
{
    public string Label => Simulated ? "USB mô phỏng" : "USB Windows";
}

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

    public Task<DemoRun> RunAsync(IEnumerable<DemoFixtureId> selection, CancellationToken cancel) =>
        RunEmbeddedAsync(selection, new DemoOrigin(Simulated: true), static () => true, cancel);

    internal Task<DemoRun> RunSimulatedAsync(IEnumerable<DemoFixtureId> selection,
        DemoOrigin origin, Func<bool> sameAttachment, CancellationToken cancel)
    {
        if (!origin.Simulated) throw new ArgumentException("Tệp nhúng phải thuộc phiên USB mô phỏng.", nameof(origin));
        RequireImportApproval(origin);
        return RunEmbeddedAsync(selection, origin, sameAttachment, cancel);
    }

    Task<DemoRun> RunEmbeddedAsync(IEnumerable<DemoFixtureId> selection,
        DemoOrigin origin, Func<bool> sameAttachment, CancellationToken cancel)
    {
        var fixtures = selection.Distinct().Select(DemoFixtures.Get).ToDictionary(fixture => fixture.Name);
        return ProcessAsync(fixtures.Values.Select(fixture => (fixture.Name, (DemoFixture?)fixture)).ToArray(),
            (name, token) => DemoFixtures.ReadAsync(fixtures[name], token), sameAttachment, origin, cancel);
    }

    public Task<DemoRun> RunUsbPngAsync(IEnumerable<string> selection,
        Func<string, CancellationToken, Task<byte[]>> readSnapshot, Func<bool> sameAttachment,
        DemoOrigin origin, CancellationToken cancel)
    {
        RequireImportApproval(origin);
        var pngs = new[] { DemoFixtureId.GoldCircle, DemoFixtureId.GreenSquare, DemoFixtureId.TextFake }
            .Select(DemoFixtures.Get).ToDictionary(fixture => fixture.Name, StringComparer.Ordinal);
        var files = selection.Distinct(StringComparer.Ordinal)
            .Select(name => (name, pngs.GetValueOrDefault(name))).ToArray();
        return ProcessAsync(files, readSnapshot, sameAttachment, origin, cancel);
    }

    static void RequireImportApproval(DemoOrigin origin)
    {
        if (origin.AttachmentId is not Guid id || id == Guid.Empty ||
            origin.DeviceDecision is not (DecisionReason.AllowedOnce or DecisionReason.Remembered))
            throw new ArgumentException("Phiên gắn USB chưa được cho phép nhập.", nameof(origin));
    }

    async Task<DemoRun> ProcessAsync((string Name, DemoFixture? Fixture)[] files,
        Func<string, CancellationToken, Task<byte[]>> readSnapshot, Func<bool> sameAttachment,
        DemoOrigin origin, CancellationToken cancel)
    {
        if (files.Length == 0) throw new ArgumentException("Chọn ít nhất một tệp.", nameof(files));
        void EnsureAttachment()
        {
            cancel.ThrowIfCancellationRequested();
            if (!sameAttachment()) throw new OperationCanceledException("Phiên gắn USB đã thay đổi.", cancel);
        }

        EnsureAttachment();
        var id = Guid.NewGuid();
        string staging = repository.CreateStaging(id);
        try
        {
            var results = new List<DemoResult>(files.Length);
            foreach (var (name, fixture) in files)
            {
                EnsureAttachment();
                if (fixture is null)
                {
                    results.Add(new(DemoResult.Unrecognized, null, null, "Tệp nằm ngoài bộ mẫu PNG được phép.", name));
                    continue;
                }

                byte[] snapshot;
                try { snapshot = await readSnapshot(name, cancel).ConfigureAwait(false); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    EnsureAttachment();
                    string reason = ex switch
                    {
                        PngInputLimitException => ex.Message,
                        _ when origin.Simulated => "Tệp mẫu thiếu hoặc không khớp SHA-256.",
                        InvalidDataException => "Tệp không phải tệp thường trong thư mục gốc USB.",
                        _ => "Không đọc được tệp từ USB."
                    };
                    results.Add(new(fixture.Id, null, null, reason));
                    continue;
                }
                EnsureAttachment();
                results.Add(await InspectAsync(fixture, snapshot, staging, cancel).ConfigureAwait(false));
            }
            var run = new DemoRun(id, results, origin);
            repository.Commit(run, EnsureAttachment);
            return run;
        }
        finally
        {
            repository.DiscardStaging(id);
        }
    }

    async Task<DemoResult> InspectAsync(DemoFixture fixture, byte[] snapshot, string staging, CancellationToken cancel)
    {
        if (snapshot.Length > DemoFixtures.InputLimit(fixture))
            return new(fixture.Id, null, null, "Tệp vượt kích thước cho phép.");
        var input = new ScanInput(fixture.Id, DemoFixtureManifest.Hash(snapshot), snapshot);
        var results = new List<string>(engines.Length);
        string AuditedReason(string reason) => $"{reason} [{string.Join("; ", results)}]";
        if (input.Sha256 != fixture.InputHash)
            return new(fixture.Id, input.Sha256, null, "Tệp mẫu không khớp SHA-256.");
        foreach (var engine in engines)
        {
            var scan = await ScanAsync(engine, input, cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            results.Add($"{engine.Name}: {scan.Status}");
            if (scan.Status != ScanStatus.NoDetection)
                return new(fixture.Id, input.Sha256, null,
                    AuditedReason(scan.Detail ?? "Engine không xác nhận tệp đủ điều kiện xử lý."));
        }
        if (!fixture.CanSanitize)
            return new(fixture.Id, input.Sha256, null, "Tệp mẫu không có đầu ra được phép.");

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
