using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;

internal static class LocalRun
{
    private const string RootPrefix = "central-lab-local-";
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(12);
    private static readonly Regex RootSuffix = new(
        @"^(?:[a-zA-Z0-9]{8}[.][a-zA-Z0-9]{3}|[a-zA-Z0-9]{6})$",
        RegexOptions.CultureInvariant);

    internal static async Task<int> Run(bool interactive)
    {
        DirectoryInfo root = Directory.CreateTempSubdirectory(RootPrefix);
        LocalHost? host = null;
        var children = new List<Child>();
        try
        {
            string database = Path.Combine(root.FullName, "lab.db");
            host = await LocalHost.StartAsync(database, create: true);
            int port = host.Origin.Port;
            children.Add(Child.Start("A", port, root.Name));
            children.Add(Child.Start("B", port, root.Name));
            foreach (var child in children)
                await child.WaitReadyAsync();

            if (interactive)
            {
                using var client = LocalHost.Client(host.Origin);
                Console.WriteLine($"Dashboard: {host.Origin}dashboard");
                Console.WriteLine(Program.Dashboard(await Program.FleetSnapshot(client)));
                Console.WriteLine("Nhấn Enter để rút USB A và dừng nhịp B.");
                if (!await WaitForEnterAsync())
                    return 0;
                await ExpectAsync(0, children[0], "detach");
                Console.WriteLine(Program.Dashboard(await Program.FleetSnapshot(client)));
                host.Revoke("B");
                Console.WriteLine("Tải lại sau 90 giây để thấy B offline. Nhấn Enter để dừng.");
                await WaitForEnterAsync();
                return 0;
            }

            using (var client = LocalHost.Client(host.Origin))
            {
                await LocalChecks.Before(client);
                await ExpectAsync(HttpStatusCode.Forbidden, children[0], "cross");
                await ExpectAsync(HttpStatusCode.Forbidden, children[1], "cross");
                Console.WriteLine("PASS cross-machine heartbeat rejected");
                await ExpectAsync(HttpStatusCode.Forbidden, children[0], "read");
                await ExpectAsync(HttpStatusCode.Forbidden, children[1], "read");
                Console.WriteLine("PASS cross-machine fleet read rejected");

                host.Revoke("B");
                await host.DisposeAsync();
                host = null;

                await ExpectAsync(1, children[0], "detach");
                Console.WriteLine("PASS outage queued detach");

                host = await LocalHost.StartAsync(database, create: false, port: port,
                    clockOffset: TimeSpan.FromSeconds(LabApi.OfflineSeconds));
                using var restarted = LocalHost.Client(host.Origin);
                await ExpectAsync(HttpStatusCode.Unauthorized, children[1], "heartbeat");
                Console.WriteLine("PASS revocation rejected heartbeat after SQLite restart (+90s test clock)");
                await ExpectAsync(HttpStatusCode.NoContent, children[0], "heartbeat");
                await ExpectAsync(0, children[0], "flush");
                await ExpectAsync(0, children[0], "detach");
                Console.WriteLine("PASS replay drained queue and repeated acknowledged event");
                await LocalChecks.After(restarted);
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Local run failed: {ex.GetType().Name}");
            return 1;
        }
        finally
        {
            foreach (var child in children)
                await child.DisposeAsync();
            if (host is not null)
                await host.DisposeAsync();
            root.Delete(recursive: true);
        }
    }

    internal static async Task<int> RunAgentAsync(string machine)
    {
        if (!Console.IsInputRedirected || !Console.IsOutputRedirected)
            return 1;
        string? portLine = await Console.In.ReadLineAsync();
        string? nameLine = await Console.In.ReadLineAsync();
        if (!int.TryParse(portLine, out int port) || port is <= 0 or > 65535 ||
            !IsSafeRootName(nameLine))
            return 1;
        string queuePath = Path.Combine(Path.GetTempPath(), nameLine!, "queue-" + machine);
        var origin = new Uri($"http://127.0.0.1:{port}/");
        return await LocalAgent.Run(machine, origin, queuePath);
    }

    private static bool IsSafeRootName(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return false;
        if (!name.StartsWith(RootPrefix, StringComparison.Ordinal))
            return false;
        string suffix = name.Substring(RootPrefix.Length);
        if (!RootSuffix.IsMatch(suffix))
            return false;
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return false;
        string full = Path.Combine(Path.GetTempPath(), name);
        return Directory.Exists(full);
    }

    private static async Task<bool> WaitForEnterAsync()
    {
        using var cts = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };
        Console.CancelKeyPress += handler;
        try
        {
            return await Task.Run(Console.ReadLine).WaitAsync(cts.Token) is not null;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            return false;
        }
        finally
        {
            Console.CancelKeyPress -= handler;
        }
    }

    private static Task ExpectAsync(HttpStatusCode expected, Child child, string command) =>
        ExpectAsync((int)expected, child, command);

    private static async Task ExpectAsync(int expected, Child child, string command)
    {
        string reply = await child.CommandAsync(command);
        if (!int.TryParse(reply, out int code) || code != expected)
            throw new InvalidOperationException($"{command} returned {SafeCode(reply)}, expected {expected}.");
    }

    private static string SafeCode(string reply)
    {
        return int.TryParse(reply, out int code)
            ? code.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : "non-numeric";
    }

    private sealed class Child : IAsyncDisposable
    {
        private readonly Process process;
        private bool disposed;

        private Child(Process process) => this.process = process;

        internal static Child Start(string machine, int port, string rootName)
        {
            string executable = Environment.ProcessPath ??
                throw new InvalidOperationException("The current executable is unavailable.");
            string assembly = typeof(Program).Assembly.Location;
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true
            };
            if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(assembly) || !File.Exists(assembly))
                    throw new InvalidOperationException("The application assembly is unavailable.");
                startInfo.ArgumentList.Add(assembly);
            }
            startInfo.ArgumentList.Add("--local-agent");
            startInfo.ArgumentList.Add(machine);

            var process = Process.Start(startInfo) ??
                throw new InvalidOperationException("The local agent did not start.");
            try
            {
                Console.WriteLine($"Agent {machine} PID {process.Id}");
                process.StandardInput.WriteLine(port.ToString(System.Globalization.CultureInfo.InvariantCulture));
                process.StandardInput.WriteLine(rootName);
                process.StandardInput.Flush();
                return new Child(process);
            }
            catch
            {
                if (!process.HasExited)
                    process.Kill();
                process.Dispose();
                throw;
            }
        }

        internal async Task WaitReadyAsync()
        {
            using var timeout = new CancellationTokenSource(Deadline);
            string? line = await process.StandardOutput.ReadLineAsync(timeout.Token);
            if (line != "READY")
                throw new InvalidOperationException("The local agent did not become ready.");
        }

        internal async Task<string> CommandAsync(string command)
        {
            await process.StandardInput.WriteLineAsync(command);
            await process.StandardInput.FlushAsync();
            using var timeout = new CancellationTokenSource(Deadline);
            string? reply = await process.StandardOutput.ReadLineAsync(timeout.Token);
            if (reply is null)
                throw new InvalidOperationException("The local agent exited unexpectedly.");
            return reply.Trim();
        }

        public async ValueTask DisposeAsync()
        {
            if (disposed)
                return;
            disposed = true;
            try
            {
                process.StandardInput.Close();
                using var timeout = new CancellationTokenSource(Deadline);
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException)
            {
                if (!process.HasExited)
                    process.Kill();
                await process.WaitForExitAsync().WaitAsync(Deadline);
            }
            finally
            {
                process.Dispose();
            }
        }

    }
}
