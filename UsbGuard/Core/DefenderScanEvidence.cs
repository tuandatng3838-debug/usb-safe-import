namespace UsbGuard.Core;

internal static class DefenderScanEvidence
{
    public static ScanOutcome Evaluate(string path, int exitCode, string output, bool unchanged,
        IReadOnlyList<string> detectionPaths)
    {
        if (detectionPaths.Any(value => value.Split([';', '\r', '\n'], StringSplitOptions.TrimEntries)
            .Any(resource => resource.Equals(path, StringComparison.OrdinalIgnoreCase) ||
                resource.Equals("file:_" + path, StringComparison.OrdinalIgnoreCase))))
            return new(ScanStatus.Detected, "Defender ghi nhận phát hiện trên bản sao quét.");
        if (!unchanged)
            return new(ScanStatus.Unavailable, "Bản sao quét đã thay đổi hoặc biến mất.");
        if (exitCode != 0)
            return new(ScanStatus.Error, "Defender trả về lỗi quét.");

        string confirmation = $"Scanning {path} found no threats.";
        var summaries = output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(line => line is not ("Scan starting..." or "Scan finished.")).ToArray();
        bool confirmed = summaries is [var summary] && summary.Equals(confirmation, StringComparison.OrdinalIgnoreCase);
        return confirmed ? new(ScanStatus.NoDetection) :
            new(ScanStatus.Unavailable, "Defender không xác nhận kết quả cho đúng bản sao quét.");
    }
}
