using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace UsbGuard.Core;

public sealed class DefenderScanEngine : IScanEngine
{
    const string LogName = "Microsoft-Windows-Windows Defender/Operational";

    public string Name => "microsoft-defender/v1";

    /// <summary>Có tìm thấy MpCmdRun.exe trên máy này hay không.</summary>
    public static bool ScannerAvailable => FindScanner() is not null;

    public async Task<ScanOutcome> ScanAsync(ScanInput input, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        var fixture = DemoFixtureManifest.Get(input.FixtureId);
        int limit = DemoFixtures.InputLimit(fixture);
        if (!fixture.CanSanitize || input.Sha256 != fixture.InputHash ||
            input.Bytes.Length > limit || !fixture.IsKnownInput(input.Bytes.Span))
            return new(ScanStatus.Detected, "Tệp nằm ngoài bộ mẫu đã duyệt.");

        string? scanner = FindScanner();
        if (scanner is null) return new(ScanStatus.Unavailable, "Không tìm thấy Microsoft Defender.");
        var directory = Directory.CreateTempSubdirectory("UsbGuard-defender-");
        string path = Path.Combine(directory.FullName, fixture.Name);
        var started = DateTime.UtcNow;
        try
        {
            await using (var copy = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await copy.WriteAsync(input.Bytes, cancel).ConfigureAwait(false);

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            deadline.CancelAfter(TimeSpan.FromSeconds(25));
            var (exitCode, output) = await RunScanner(scanner, path, deadline.Token).ConfigureAwait(false);
            var detections = ReadDetectionPaths(started);
            return DefenderScanEvidence.Evaluate(path, exitCode, output, HasExpectedHash(path, fixture.InputHash), detections);
        }
        catch (EventLogException)
        {
            return new(ScanStatus.Unavailable, "Không đọc được nhật ký Microsoft Defender.");
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return new(ScanStatus.TimedOut, "Defender vượt thời gian cho phép.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode is 2 or 3 or 5)
        {
            return new(ScanStatus.Unavailable, "Không thể khởi chạy Microsoft Defender với quyền hiện tại.");
        }
        catch (Win32Exception)
        {
            return new(ScanStatus.Error, "Lỗi khi khởi chạy Microsoft Defender.");
        }
        finally
        {
            // Each run owns one disposable copy. Never remove a folder recursively.
            try { File.Delete(path); directory.Delete(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    static string? FindScanner()
    {
        string platform = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Microsoft", "Windows Defender", "Platform");
        if (Directory.Exists(platform))
        {
            string? current = Directory.EnumerateDirectories(platform)
                .Select(path => (Executable: Path.Combine(path, "MpCmdRun.exe"),
                    Version: Version.TryParse(Path.GetFileName(path).Split('-')[0], out var version) ? version : null))
                .Where(candidate => candidate.Version is not null && File.Exists(candidate.Executable))
                .OrderByDescending(candidate => candidate.Version)
                .Select(candidate => candidate.Executable)
                .FirstOrDefault();
            if (current is not null) return current;
        }

        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Windows Defender", "MpCmdRun.exe");
        return File.Exists(installed) ? installed : null;
    }

    static async Task<(int ExitCode, string Output)> RunScanner(string scanner, string path, CancellationToken token)
    {
        var start = new ProcessStartInfo(scanner)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(scanner)!
        };
        // This custom scan reports its verdict for the disposable file and checks it regardless of exclusions.
        foreach (string argument in new[] { "-Scan", "-ScanType", "3", "-File", path, "-DisableRemediation" })
            start.ArgumentList.Add(argument);
        token.ThrowIfCancellationRequested();
        using var process = Process.Start(start) ?? throw new IOException("Cannot start Defender scan.");
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(token);
            var stderr = process.StandardError.ReadToEndAsync(token);
            await Task.WhenAll(process.WaitForExitAsync(token), stdout, stderr).WaitAsync(token).ConfigureAwait(false);
            return (string.IsNullOrWhiteSpace(await stderr.ConfigureAwait(false)) ? process.ExitCode : -1,
                await stdout.ConfigureAwait(false));
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(); }
                catch (InvalidOperationException) { } // The command exited between the check and Kill.
            }
        }
    }

    static List<string> ReadDetectionPaths(DateTime since)
    {
        string time = since.ToString("O", CultureInfo.InvariantCulture);
        var query = new EventLogQuery(LogName, PathType.LogName,
            $"*[System[(EventID=1116 or EventID=1117) and TimeCreated[@SystemTime >= '{time}']]]");
        using var reader = new EventLogReader(query);
        XNamespace schema = "http://schemas.microsoft.com/win/2004/08/events/event";
        var paths = new List<string>();
        while (reader.ReadEvent() is { } record)
        {
            using (record)
            {
                var xml = XDocument.Parse(record.ToXml());
                paths.AddRange(xml.Descendants(schema + "Data")
                    .Where(field => (string?)field.Attribute("Name") == "Path").Select(field => field.Value));
            }
        }
        return paths;
    }

    static bool HasExpectedHash(string path, string expected)
    {
        try
        {
            using var file = File.OpenRead(path);
            return file.Length <= LabPngSnapshot.MaxInputBytes && Convert.ToHexString(SHA256.HashData(file)) == expected;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
