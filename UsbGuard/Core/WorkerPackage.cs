using System.Runtime.InteropServices;

namespace UsbGuard.Core;

internal static class WorkerPackage
{
    internal const string ExecutableName = "UsbGuard.Worker.exe";
    const string ManifestName = "worker-files.txt";

    static readonly string[] RequiredFiles = [ExecutableName, "UsbGuard.Worker.dll",
        "UsbGuard.Worker.deps.json", "UsbGuard.Worker.runtimeconfig.json",
        "Microsoft.Windows.SDK.NET.dll", "WinRT.Runtime.dll"];

    static readonly string[] RuntimeFiles = ["hostfxr.dll", "hostpolicy.dll", "coreclr.dll",
        "System.Private.CoreLib.dll", "System.Windows.Forms.dll"];

    static string DirectoryPath => Path.Combine(AppContext.BaseDirectory, "Worker");
    static string ManifestPath => Path.Combine(DirectoryPath, ManifestName);
    static bool IsBundled => File.Exists(ManifestPath) || string.Equals(
        Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),
        Path.TrimEndingDirectorySeparator(RuntimeEnvironment.GetRuntimeDirectory()),
        StringComparison.OrdinalIgnoreCase);

    internal static string? SharedRuntimeRoot
    {
        get
        {
            if (IsBundled) return null;
            string root = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
            return File.Exists(Path.Combine(root, "dotnet.exe")) ? root : null;
        }
    }

    internal static bool HasRuntime => IsBundled || SharedRuntimeRoot is not null;

    internal static bool FilesPresent()
    {
        try { _ = GetFiles(); return true; }
        catch (IOException) { return false; }
        catch (InvalidDataException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    internal static string[] GetFiles()
    {
        string[] names = RequiredFiles;
        if (IsBundled)
        {
            names = File.ReadAllLines(ManifestPath);
            var listed = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            if (listed.Count != names.Length ||
                !RequiredFiles.Concat(RuntimeFiles).All(listed.Contains) ||
                names.Any(name => name.Length == 0 || name.EndsWith('.') || name.EndsWith(' ') ||
                    name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    name.Equals(ManifestName, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Invalid bundled Worker file list.");
        }

        string[] files = names.Select(name => Path.Combine(DirectoryPath, name)).ToArray();
        if (files.Any(path => !File.Exists(path)))
            throw new FileNotFoundException("Worker package is incomplete.");
        return files;
    }
}
