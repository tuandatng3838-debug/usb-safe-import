namespace UsbGuard.Core;

public enum Verdict { Safe, Suspicious, Dangerous }

public record ScanResult(string Path, string Sha256, Verdict Verdict, string Reason);

public record UsbDriveInfo(string Model, string Label, DeviceSnapshot Device, IReadOnlyList<string> PnpAncestors);

public static class AppPaths
{
    public static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UsbGuard");
    public static string Clean => Path.Combine(Root, "Clean");
}
