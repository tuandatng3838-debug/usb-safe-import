using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace UsbGuard.Core;

/// <summary>Đo môi trường Windows thật. Logic đánh giá nằm ở EnvironmentCheck.</summary>
internal static class WindowsEnvironmentProbe
{
    public static EnvironmentSnapshot Capture() => new(
        Environment.OSVersion.Version,
        RuntimeInformation.OSArchitecture.ToString(),
        ReadEdition(),
        SandboxLauncher.IsAvailable,
        DefenderScanEngine.ScannerAvailable,
        WorkerFilesPresent(),
        WorkerAppContainer.FindDotNetRoot() is not null,
        CanWrite(AppPaths.Root) && CanWrite(ViewsRoot()));

    static string? ReadEdition()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        return key?.GetValue("EditionID") as string;
    }

    static bool WorkerFilesPresent() => WorkerAppContainer.RequiredFiles.All(name =>
        File.Exists(Path.Combine(AppContext.BaseDirectory, "Worker", name)));

    // Cùng đường dẫn với MainForm.Demo.cs.
    internal static string ViewsRoot() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "UsbSafeImportViews");

    static bool CanWrite(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string probe = Path.Combine(folder, ".write-test-" + Guid.NewGuid().ToString("N"));
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
