using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace UsbGuard.Core;

internal enum SandboxSessionState { NoRunning, Running, Unknown }
internal sealed record SandboxCliResult(int ExitCode, string Output, string Error);

internal static class SandboxSessionProbe
{
    const int PackagedSandboxBuild = 26100;
    const int OutputLimit = 64 * 1024;
    static readonly TimeSpan Deadline = TimeSpan.FromSeconds(4);

    public static async Task<SandboxSessionState> CheckAsync()
    {
        try
        {
            string? executable = FindCli();
            if (executable is not null)
                return await AssessCliAsync(cancel => RunCliAsync(executable, cancel), Deadline).ConfigureAwait(false);
            return ReadLegacyState(Environment.OSVersion.Version.Build, LegacyClientRunning);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException)
        {
            return SandboxSessionState.Unknown;
        }
    }

    public static async Task<SandboxSessionState> AssessCliAsync(
        Func<CancellationToken, Task<SandboxCliResult>> read, TimeSpan deadline)
    {
        using var stop = new CancellationTokenSource(deadline);
        try
        {
            SandboxCliResult reply = await Task.Run(() => read(stop.Token), stop.Token)
                .WaitAsync(stop.Token).ConfigureAwait(false);
            if (reply.ExitCode != 0 || !string.IsNullOrWhiteSpace(reply.Error) || reply.Output.Length > OutputLimit)
                return SandboxSessionState.Unknown;
            return Parse(reply.Output);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or
            InvalidOperationException or OperationCanceledException or JsonException)
        {
            return SandboxSessionState.Unknown;
        }
    }

    static SandboxSessionState Parse(string output)
    {
        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return SandboxSessionState.Unknown;
        var lists = root.EnumerateObject().Where(property => property.NameEquals("WindowsSandboxEnvironments")).ToArray();
        if (lists.Length != 1 || lists[0].Value.ValueKind != JsonValueKind.Array)
            return SandboxSessionState.Unknown;
        foreach (var row in lists[0].Value.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object) return SandboxSessionState.Unknown;
            var ids = row.EnumerateObject().Where(property => property.NameEquals("Id")).ToArray();
            if (ids.Length != 1 || ids[0].Value.ValueKind != JsonValueKind.String ||
                !Guid.TryParseExact(ids[0].Value.GetString(), "D", out Guid session) || session == Guid.Empty)
                return SandboxSessionState.Unknown;
        }
        return lists[0].Value.GetArrayLength() == 0 ? SandboxSessionState.NoRunning : SandboxSessionState.Running;
    }

    static string? FindCli()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new[] { Path.Combine(Environment.SystemDirectory, "wsb.exe"),
            Path.Combine(local, "Microsoft", "WindowsApps", "wsb.exe") };
        foreach (string path in candidates)
        {
            try
            {
                if (File.GetAttributes(path).HasFlag(FileAttributes.Directory))
                    throw new IOException("Windows Sandbox CLI path is a directory.");
                return path;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return null;
    }

    public static SandboxSessionState ReadLegacyState(int windowsBuild, Func<bool> isRunning)
    {
        // On packaged Windows, an absent alias can mean the app is still installed and running.
        if (windowsBuild is <= 0 or >= PackagedSandboxBuild) return SandboxSessionState.Unknown;
        return isRunning() ? SandboxSessionState.Running : SandboxSessionState.NoRunning;
    }

    static bool LegacyClientRunning()
    {
        foreach (string name in new[] { "WindowsSandbox", "WindowsSandboxClient" })
        {
            var clients = Process.GetProcessesByName(name);
            foreach (var client in clients) client.Dispose();
            if (clients.Length > 0) return true;
        }
        return false;
    }

    static async Task<SandboxCliResult> RunCliAsync(string executable, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add("--raw");
        start.ArgumentList.Add("list");
        using var probe = Process.Start(start) ?? throw new InvalidOperationException("Windows Sandbox CLI did not start.");
        try
        {
            var output = ReadBoundedAsync(probe.StandardOutput, cancel);
            var error = ReadBoundedAsync(probe.StandardError, cancel);
            await Task.WhenAll(output, error, probe.WaitForExitAsync(cancel)).ConfigureAwait(false);
            return new(probe.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        finally
        {
            // This process is only the list probe. Never terminate guests or child processes.
            try { if (!probe.HasExited) probe.Kill(); }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
        }
    }

    static async Task<string> ReadBoundedAsync(StreamReader stream, CancellationToken cancel)
    {
        var output = new System.Text.StringBuilder();
        var buffer = new char[2048];
        int count;
        while ((count = await stream.ReadAsync(buffer.AsMemory(), cancel).ConfigureAwait(false)) != 0)
        {
            if (output.Length + count > OutputLimit) throw new IOException("Windows Sandbox CLI output exceeds the limit.");
            output.Append(buffer, 0, count);
        }
        return output.ToString();
    }
}
