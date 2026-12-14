using System.Management;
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
        SandboxEnabled(),
        DefenderScanEngine.ScannerAvailable,
        WorkerFilesPresent(),
        WorkerRuntimeFound(),
        CanWrite(AppPaths.Root) && CanWrite(ViewsRoot()));

    static string? ReadEdition()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        return key?.GetValue("EditionID") as string;
    }

    static bool SandboxEnabled()
    {
        if (!SandboxLauncher.IsAvailable)
            return false;

        try
        {
            using var query = new ManagementObjectSearcher(
                "SELECT InstallState FROM Win32_OptionalFeature WHERE Name = 'Containers-DisposableClientVM'");
            using var features = query.Get();
            foreach (ManagementObject feature in features)
            {
                using (feature)
                    return feature["InstallState"] is 1u;
            }
            return false;
        }
        catch (ManagementException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (COMException) { return false; }
    }

    static bool WorkerFilesPresent()
    {
        string[] requiredFiles = ["UsbGuard.Worker.exe", "UsbGuard.Worker.dll",
            "UsbGuard.Worker.deps.json", "UsbGuard.Worker.runtimeconfig.json",
            "Microsoft.Windows.SDK.NET.dll", "WinRT.Runtime.dll"];
        return requiredFiles.All(name => File.Exists(Path.Combine(AppContext.BaseDirectory, "Worker", name)));
    }

    static bool WorkerRuntimeFound()
    {
        string runtime = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        return File.Exists(Path.Combine(runtime, "dotnet.exe"));
    }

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
