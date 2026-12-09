namespace UsbGuard.Core;

public enum ScanStatus { Unavailable, NoDetection, Detected, Error, TimedOut }

public sealed record ScanInput(DemoFixtureId FixtureId, string Sha256, ReadOnlyMemory<byte> Bytes);

public sealed record ScanOutcome(ScanStatus Status, string? Detail = null);

public interface IScanEngine
{
    string Name { get; }
    Task<ScanOutcome> ScanAsync(ScanInput input, CancellationToken cancel);
}

public sealed class FixtureScanEngine : IScanEngine
{
    public string Name => "fixture-rules/v1";

    public Task<ScanOutcome> ScanAsync(ScanInput input, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        var fixture = DemoFixtureManifest.Get(input.FixtureId);
        if (input.Bytes.Length > LabPngSnapshot.MaxInputBytes || fixture.InputHash != input.Sha256 ||
            !fixture.IsKnownInput(input.Bytes.Span))
            return Task.FromResult(new ScanOutcome(ScanStatus.Detected, "Tệp mẫu không khớp SHA-256."));
        if (fixture.PixelHash is null || !DemoFixtures.IsPng(input.Bytes.Span))
            return Task.FromResult(new ScanOutcome(ScanStatus.Detected, "Chữ ký PNG không hợp lệ."));
        return Task.FromResult(new ScanOutcome(ScanStatus.NoDetection));
    }
}
