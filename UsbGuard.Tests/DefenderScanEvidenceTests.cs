using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public sealed class DefenderScanEvidenceTests
{
    const string Sample = @"C:\Lab\fixture-92\gold-circle.png";
    const string Other = @"C:\Lab\fixture-92\gold-circle.png.bak";

    [Fact]
    public void CleanRequiresExactConfirmationAndUnchangedSnapshot()
    {
        string clean = $"Scan finished.\r\nScanning {Sample} found no threats.\r\n";
        Assert.Equal(ScanStatus.NoDetection, DefenderScanEvidence.Evaluate(Sample, 0, clean, true, []).Status);
        Assert.Equal(ScanStatus.Unavailable, DefenderScanEvidence.Evaluate(Sample, 0, clean, false, []).Status);
        Assert.Equal(ScanStatus.Error, DefenderScanEvidence.Evaluate(Sample, 2, clean, true, []).Status);
        Assert.Equal(ScanStatus.Unavailable, DefenderScanEvidence.Evaluate(Sample, 0, "Scan finished.", true, []).Status);
        Assert.Equal(ScanStatus.Unavailable,
            DefenderScanEvidence.Evaluate(Sample, 0, $"Scanning {Other} found no threats.", true, []).Status);
        Assert.Equal(ScanStatus.Unavailable,
            DefenderScanEvidence.Evaluate(Sample, 0, clean + "Unexpected scan summary.\r\n", true, []).Status);
    }

    [Fact]
    public void OnlyDetectionForTheSameFileOverridesCleanOutput()
    {
        string clean = $"Scanning {Sample} found no threats.";
        Assert.Equal(ScanStatus.NoDetection,
            DefenderScanEvidence.Evaluate(Sample, 0, clean, true, [$"file:_{Other}"]).Status);
        Assert.Equal(ScanStatus.Detected,
            DefenderScanEvidence.Evaluate(Sample, 2, "", false, [$"file:_{Other}; file:_{Sample}"]).Status);
        Assert.Equal(ScanStatus.Detected,
            DefenderScanEvidence.Evaluate(Sample, 0, clean, true, [$"file:_{Sample}"]).Status);
    }
}
