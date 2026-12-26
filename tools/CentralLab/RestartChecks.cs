using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

internal static class RestartChecks
{
    private const string DatabaseName = "lab.db";
    private const string QueueName = "queue";
    private const string RootPrefix = "central-lab-";
    private static readonly DateTime Start = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime ScenarioClock = Start.AddSeconds(4 * LabApi.CadenceSeconds);
    private static readonly UsbEvent AttachA = new("A", "A", 7, 1, Start.AddSeconds(30),
        "attach", "allow", "ok", 1);
    private static readonly UsbEvent DetachA = new("A", "A", 7, 2, Start.AddSeconds(60),
        "detach", "none", "ok", 1);
    private static readonly UsbEvent AttachB = new("B", "B", 8, 1, Start.AddSeconds(30),
        "attach", "deny", "failed", 1);

    internal static async Task<int> RunDemoAsync()
    {
        string? ownedRoot = null;
        try
        {
            RestartRun run = await StartFirstHalfAsync();
            ownedRoot = run.Root;
            Console.Write(run.Transcript);

            using (var api = new LabApi(run.Database, ScenarioClock))
            using (var client = Client(api))
            {
                Checks.Require(run.ChildProcessId != run.ParentProcessId,
                    "The restart did not cross a process boundary.");
                var queue = new AgentQueue(run.QueuePath, "A");
                string beforeReplay = await Program.FleetSnapshot(client);
                RequireOriginalState(beforeReplay);
                int pending = queue.Pending().Length;
                Checks.Require(pending == 1, "The restarted queue did not retain pending A report #2.");
                FleetRow[] original = ReadRows(beforeReplay);
                Console.WriteLine(
                    $"Khởi động lại thật: PID con {run.ChildProcessId} → PID cha {run.ParentProcessId}; " +
                    $"trước gửi lại hàng đợi A={pending}; lịch sử gốc A={original[0].History.Length}, " +
                    $"B={original[1].History.Length}.");

                HttpStatusCode? retryStatus = null;
                var drained = await queue.DrainAsync(
                    Program.Sender(client, run.AuthorizationA, status => retryStatus = status));
                Checks.Require(retryStatus == HttpStatusCode.NoContent &&
                    drained == new DrainReport(1, 0, null) && queue.Pending().Length == 0,
                    "The restarted queue did not accept the replay exactly once.");
                Console.WriteLine($"Hàng đợi A sau khi gửi lại: {drained.Remaining} bản ghi chờ");
                Console.WriteLine("Gửi lại sau khởi động lại: HTTP 204, bản ghi được nhận đúng một lần.");
                string afterReplay = await Program.FleetSnapshot(client);
                Checks.Require(afterReplay == beforeReplay, "The accepted replay changed the dashboard.");
                Console.Write(await FleetTextAsync(client, api.UtcNow,
                    "A gửi bù sau khi mất ACK, chưa có heartbeat mới"));

                var conflictQueue = new AgentQueue(Path.Combine(run.Root, "conflict"), "A");
                UsbEvent changed = DetachA with { PolicyVersion = 2 };
                conflictQueue.Enqueue(changed);
                HttpStatusCode? conflictStatus = null;
                var conflict = await conflictQueue.DrainAsync(
                    Program.Sender(client, run.AuthorizationA, status => conflictStatus = status));
                Checks.Require(conflictStatus == HttpStatusCode.Conflict &&
                    conflict == new DrainReport(0, 1, SendOutcome.Rejected) &&
                    conflictQueue.Pending().Length == 1, "A changed payload was not rejected and retained.");
                Checks.Require(await Program.FleetSnapshot(client) == beforeReplay,
                    "The conflict changed the dashboard or machine B.");
                Console.WriteLine("Gửi lại cùng mã với dữ liệu khác: HTTP 409, " +
                    $"hàng đợi giữ {conflictQueue.Pending().Length} bản ghi chờ; lịch sử và máy B không đổi.");

                await BeatAsync(client, "A", run.AuthorizationA);
                Console.Write(await FleetTextAsync(client, api.UtcNow, "A đã kết nối lại"));
            }
            return 0;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("Demo failed.");
            return 1;
        }
        finally
        {
            if (ownedRoot is not null)
                TryDeleteOwnedRoot(ownedRoot);
        }
    }

    internal static async Task<int> RunChildAsync()
    {
        // Refuse interactive use so synthetic enrollment credentials never reach a console.
        if (!Console.IsInputRedirected || !Console.IsOutputRedirected)
            return 1;
        try
        {
            string? root = await Console.In.ReadLineAsync();
            if (root is null || !IsOwnedRoot(root))
                return 1;

            string database = Path.Combine(root, DatabaseName);
            string queuePath = Path.Combine(root, QueueName);
            var transcript = new StringBuilder();
            using var api = new LabApi(database, Start, createDatabase: true);
            using var client = Client(api);

            string a = await Program.Enroll(client, "A", LabApi.TokenA);
            string b = await Program.Enroll(client, "B", LabApi.TokenB);
            await BeatAsync(client, "A", a);
            transcript.Append(await FleetTextAsync(client, api.UtcNow, "Chỉ máy A đã liên hệ"));
            api.Advance(LabApi.CadenceSeconds);
            await BeatAsync(client, "A", a);
            await BeatAsync(client, "B", b);
            await ReportAsync(client, a, AttachA);
            await ReportAsync(client, b, AttachB);
            transcript.Append(await FleetTextAsync(client, api.UtcNow, "Hai máy đã gửi sự kiện gắn USB"));
            api.Advance(LabApi.CadenceSeconds);
            var queued = new UsbEvent("A", "A", 7, 2, api.UtcNow, "detach", "none", "ok", 1);
            await BeatAsync(client, "B", b);
            api.Advance(2 * LabApi.CadenceSeconds);
            new AgentQueue(queuePath, "A").Enqueue(queued);
            var queue = new AgentQueue(queuePath, "A");
            transcript.Append(await FleetTextAsync(client, api.UtcNow,
                "A mất kết nối, bản ghi rút USB đang chờ gửi"));
            transcript.AppendLine($"Hàng đợi A trước khi gửi: {queue.Pending().Length} bản ghi chờ");
            var sender = Program.Sender(client, a);
            // The API accepts the head report, but the agent never records the acknowledgement.
            SendOutcome? firstSend = null;
            var lostAck = await queue.DrainAsync(async report =>
            {
                SendOutcome actual = await sender(report);
                firstSend = actual;
                return actual == SendOutcome.Acknowledged ? SendOutcome.Failed : actual;
            });
            if (firstSend != SendOutcome.Acknowledged ||
                lostAck != new DrainReport(0, 1, SendOutcome.Failed) || queue.Pending().Length != 1)
                return 1;
            transcript.AppendLine($"Hàng đợi A sau khi mất ACK: {queue.Pending().Length} bản ghi chờ");

            string result = JsonSerializer.Serialize(
                new ChildHandoff(a, b, transcript.ToString()), Program.WebJson);
            Console.Out.WriteLine(result);
            return 0;
        }
        catch (Exception)
        {
            return 1;
        }
    }

    internal static async Task CheckDiskRestartAsync()
    {
        string? ownedRoot = null;
        try
        {
            RestartRun run = await StartFirstHalfAsync();
            ownedRoot = run.Root;
            Checks.Require(run.ChildProcessId != run.ParentProcessId && File.Exists(run.Database),
                "The child did not persist a database before exiting.");

            using (var api = new LabApi(run.Database, ScenarioClock))
            using (var client = Client(api))
            {
                await AssertRestartedPermissionsAsync(client, run);
                string snapshot = await Program.FleetSnapshot(client);
                RequireOriginalState(snapshot);
                RequirePending(run.QueuePath, DetachA);
            }

            using (var api = new LabApi(run.Database, ScenarioClock.AddSeconds(LabApi.CadenceSeconds)))
            using (var client = Client(api))
            {
                FleetRow[] rows = ReadRows(await Program.FleetSnapshot(client));
                Checks.Require(rows.Length == 2 && rows[0].Machine == "A" && rows[1].Machine == "B",
                    "The later-clock dashboard did not contain both machines.");
                RequireRow(rows[1], Start.AddSeconds(60), "offline", "applied", 1, ["B"], [AttachB]);
            }

            AssertMissingAndCorruptFailClosed(run.Root);
            await AssertWriteFailureAsync(run.Root);
        }
        finally
        {
            if (ownedRoot is not null)
                TryDeleteOwnedRoot(ownedRoot);
        }
    }

    internal static async Task CheckLostAckReplayAsync()
    {
        string? ownedRoot = null;
        try
        {
            RestartRun run = await StartFirstHalfAsync();
            ownedRoot = run.Root;
            using var api = new LabApi(run.Database, ScenarioClock);
            using var client = Client(api);
            string beforeReplay = await Program.FleetSnapshot(client);
            RequireOriginalState(beforeReplay);
            var queue = new AgentQueue(run.QueuePath, "A");
            RequirePending(queue, DetachA);

            HttpStatusCode? retryStatus = null;
            int sends = 0;
            var drained = await queue.DrainAsync(Program.Sender(client, run.AuthorizationA, status =>
            {
                retryStatus = status;
                sends++;
            }));
            Checks.Require(retryStatus == HttpStatusCode.NoContent && sends == 1 &&
                drained == new DrainReport(1, 0, null) && queue.Pending().Length == 0,
                "The lost-ACK replay did not return one 204 and empty the queue.");
            string afterReplay = await Program.FleetSnapshot(client);
            Checks.Require(afterReplay == beforeReplay,
                "The accepted replay changed persisted history, status, or another machine.");
            RequireOriginalState(afterReplay);
            int emptySends = 0;
            var empty = await queue.DrainAsync(
                Program.Sender(client, run.AuthorizationA, _ => emptySends++));
            Checks.Require(empty == new DrainReport(0, 0, null) && emptySends == 0,
                "The empty restarted queue sent another report.");
        }
        finally
        {
            if (ownedRoot is not null)
                TryDeleteOwnedRoot(ownedRoot);
        }
    }

    internal static async Task CheckConflictAndBAsync()
    {
        string? ownedRoot = null;
        try
        {
            RestartRun run = await StartFirstHalfAsync();
            ownedRoot = run.Root;
            string beforeConflict;
            string conflictPath = Path.Combine(run.Root, "conflict-queue");
            using (var api = new LabApi(run.Database, ScenarioClock))
            using (var client = Client(api))
            {
                beforeConflict = await Program.FleetSnapshot(client);
                RequireOriginalState(beforeConflict);
                UsbEvent changed = DetachA with { PolicyVersion = 2 };
                var conflictQueue = new AgentQueue(conflictPath, "A");
                conflictQueue.Enqueue(changed);
                HttpStatusCode? conflictStatus = null;
                var conflict = await conflictQueue.DrainAsync(
                    Program.Sender(client, run.AuthorizationA, status => conflictStatus = status));
                Checks.Require(conflictStatus == HttpStatusCode.Conflict &&
                    conflict == new DrainReport(0, 1, SendOutcome.Rejected),
                    "The changed payload did not receive 409 and stop the drain.");
                RequirePending(conflictPath, changed);
                string afterConflict = await Program.FleetSnapshot(client);
                Checks.Require(afterConflict == beforeConflict,
                    "The conflict changed A history or the B machine row.");
                api.Revoke("B");
            }

            using (var api = new LabApi(run.Database, ScenarioClock))
            using (var client = Client(api))
            {
                var bEvent = new UsbEvent("B", "B", 9, 2, ScenarioClock,
                    "attach", "deny", "failed", 1);
                await ExpectAsync(HttpStatusCode.Unauthorized, HttpMethod.Post, LabApi.Events("B"),
                    client, run.AuthorizationB, JsonSerializer.Serialize(bEvent, Program.WebJson));
                await ExpectAsync(HttpStatusCode.Unauthorized, HttpMethod.Post, LabApi.Heartbeat("B"),
                    client, run.AuthorizationB, Program.HeartbeatBody("applied", 1));
                await ExpectAsync(HttpStatusCode.Unauthorized, HttpMethod.Post, LabApi.Enrollment,
                    client, json: Program.EnrollmentBody("B", LabApi.TokenB));
                Checks.Require(await Program.FleetSnapshot(client) == beforeConflict,
                    "Persisted revocation changed the saved fleet state.");
            }
        }
        finally
        {
            if (ownedRoot is not null)
                TryDeleteOwnedRoot(ownedRoot);
        }
    }

    internal static async Task CheckSessionAndHeartbeatAsync()
    {
        string? ownedRoot = null;
        try
        {
            RestartRun run = await StartFirstHalfAsync();
            ownedRoot = run.Root;
            var newer = new UsbEvent("A", "A", 8, 3, ScenarioClock,
                "attach", "allow", "ok", 1);
            using (var api = new LabApi(run.Database, ScenarioClock))
            using (var client = Client(api))
            {
                var queue = new AgentQueue(run.QueuePath, "A");
                var drained = await queue.DrainAsync(Program.Sender(client, run.AuthorizationA));
                Checks.Require(drained == new DrainReport(1, 0, null),
                    "The original queued report was not replayed before the session check.");
                await ReportAsync(client, run.AuthorizationA, newer);
            }

            using (var api = new LabApi(run.Database, ScenarioClock))
            using (var client = Client(api))
            {
                var staleDetach = new UsbEvent("A", "A", 7, 4, ScenarioClock,
                    "detach", "none", "ok", 1);
                await ReportAsync(client, run.AuthorizationA, staleDetach);
                UsbEvent[] history = [AttachA, DetachA, newer, staleDetach];
                string beforeHeartbeat = await Program.FleetSnapshot(client);
                FleetRow[] rows = ReadRows(beforeHeartbeat);
                Checks.Require(rows.Length == 2 && rows[0].Machine == "A" && rows[1].Machine == "B",
                    "The reopened session dashboard did not contain both machines.");
                RequireRow(rows[0], Start.AddSeconds(30), "offline", "applied", 1, ["A"], history);
                RequireRow(rows[1], Start.AddSeconds(60), "online", "applied", 1, ["B"], [AttachB]);

                await BeatAsync(client, "A", run.AuthorizationA);
                string afterHeartbeat = await Program.FleetSnapshot(client);
                FleetRow[] reconnected = ReadRows(afterHeartbeat);
                RequireRow(reconnected[0], ScenarioClock, "online", "applied", 1, ["A"], history);
                RequireRow(reconnected[1], Start.AddSeconds(60), "online", "applied", 1, ["B"], [AttachB]);
            }
        }
        finally
        {
            if (ownedRoot is not null)
                TryDeleteOwnedRoot(ownedRoot);
        }
    }

    private static async Task<RestartRun> StartFirstHalfAsync()
    {
        string root = CreateOwnedRoot();
        try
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
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(assembly) || !File.Exists(assembly))
                    throw new InvalidOperationException("The application assembly is unavailable.");
                startInfo.ArgumentList.Add(assembly);
            }
            startInfo.ArgumentList.Add("--restart-child");

            using var process = new Process { StartInfo = startInfo };
            if (!process.Start())
                throw new InvalidOperationException("The restart helper did not start.");
            try
            {
                int childProcessId = process.Id;
                Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
                Task<string> standardError = process.StandardError.ReadToEndAsync();
                await process.StandardInput.WriteLineAsync(root);
                process.StandardInput.Close();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await process.WaitForExitAsync(timeout.Token);
                string output = await standardOutput;
                _ = await standardError;
                if (process.ExitCode != 0)
                    throw new InvalidOperationException("The restart helper failed.");

                ChildHandoff? handoff = JsonSerializer.Deserialize<ChildHandoff>(output, Program.WebJson);
                if (handoff is null || string.IsNullOrWhiteSpace(handoff.AuthorizationA) ||
                    string.IsNullOrWhiteSpace(handoff.AuthorizationB) ||
                    handoff.AuthorizationA == handoff.AuthorizationB ||
                    string.IsNullOrWhiteSpace(handoff.Transcript) ||
                    handoff.Transcript.Contains(handoff.AuthorizationA, StringComparison.Ordinal) ||
                    handoff.Transcript.Contains(handoff.AuthorizationB, StringComparison.Ordinal))
                    throw new InvalidOperationException("The restart helper returned invalid data.");

                return new RestartRun(root, Path.Combine(root, DatabaseName), Path.Combine(root, QueueName),
                    childProcessId, Environment.ProcessId, handoff.AuthorizationA,
                    handoff.AuthorizationB, handoff.Transcript);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit();
                }
            }
        }
        catch (Exception)
        {
            TryDeleteOwnedRoot(root);
            throw new InvalidOperationException("Restart helper failed.");
        }
    }

    private static async Task AssertRestartedPermissionsAsync(HttpClient client, RestartRun run)
    {
        await ExpectAsync(HttpStatusCode.Unauthorized, HttpMethod.Post, LabApi.Enrollment,
            client, json: Program.EnrollmentBody("A", LabApi.TokenA));
        await ExpectAsync(HttpStatusCode.Unauthorized, HttpMethod.Post, LabApi.Enrollment,
            client, json: Program.EnrollmentBody("B", LabApi.TokenB));
        await ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Post, LabApi.Events("A"),
            client, run.AuthorizationB, JsonSerializer.Serialize(AttachA, Program.WebJson));
        await ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Post, LabApi.Events("B"),
            client, run.AuthorizationA, JsonSerializer.Serialize(AttachB, Program.WebJson));
        await ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Post, LabApi.Events("A"),
            client, LabApi.Viewer, JsonSerializer.Serialize(DetachA, Program.WebJson));
        await ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Post, LabApi.Heartbeat("A"),
            client, LabApi.Viewer, Program.HeartbeatBody("applied", 1));
        await ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Get, LabApi.Fleet,
            client, run.AuthorizationA);
    }

    private static async Task AssertWriteFailureAsync(string root)
    {
        string database = Path.Combine(root, "write-failure.db");
        string queuePath = Path.Combine(root, "write-failure-queue");
        var report = new UsbEvent("A", "A", 41, 1, Start, "attach", "allow", "ok", 1);
        using (var api = new LabApi(database, Start, createDatabase: true))
        using (var client = Client(api))
        {
            string authorization = await Program.Enroll(client, "A", LabApi.TokenA);
            string connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = database,
                Mode = SqliteOpenMode.ReadWrite,
                Pooling = false
            }.ToString();
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using var trigger = connection.CreateCommand();
                trigger.CommandText = """
                    CREATE TRIGGER fail_event_insert
                    BEFORE INSERT ON events
                    BEGIN
                        SELECT RAISE(ABORT, 'synthetic write failure');
                    END;
                    """;
                trigger.ExecuteNonQuery();
            }

            var queue = new AgentQueue(queuePath, "A");
            queue.Enqueue(report);
            HttpStatusCode? status = null;
            var drained = await queue.DrainAsync(
                Program.Sender(client, authorization, code => status = code));
            Checks.Require(status == HttpStatusCode.ServiceUnavailable &&
                drained == new DrainReport(0, 1, SendOutcome.Failed),
                "The failed SQLite write returned an acknowledgement.");
            RequirePending(queue, report);

            FleetRow[] rows = ReadRows(await Program.FleetSnapshot(client));
            RequireRow(rows[0], null, "never-seen", null, null, [], []);
            RequireRow(rows[1], null, "never-seen", null, null, [], []);
        }

        using (var reopened = new LabApi(database, Start))
        using (var client = Client(reopened))
        {
            FleetRow[] rows = ReadRows(await Program.FleetSnapshot(client));
            RequireRow(rows[0], null, "never-seen", null, null, [], []);
            RequireRow(rows[1], null, "never-seen", null, null, [], []);
            RequirePending(new AgentQueue(queuePath, "A"), report);
        }
    }

    private static void AssertMissingAndCorruptFailClosed(string root)
    {
        string missing = Path.Combine(root, "missing.db");
        Checks.RequireThrows(() =>
        {
            using var ignored = new LabApi(missing, Start);
        }, "A missing database reopened successfully.");
        string corrupt = Path.Combine(root, "corrupt.db");
        File.WriteAllBytes(corrupt, Encoding.ASCII.GetBytes("not a sqlite database"));
        Checks.RequireThrows(() =>
        {
            using var ignored = new LabApi(corrupt, Start);
        }, "A corrupt database reopened successfully.");
    }

    private static async Task<string> FleetTextAsync(HttpClient client, DateTime utcNow, string label)
    {
        var output = new StringBuilder();
        output.AppendLine($"\n{utcNow:HH:mm:ss} UTC | {label}");
        output.Append(Program.Dashboard(await Program.FleetSnapshot(client)));
        return output.ToString();
    }

    private static async Task BeatAsync(HttpClient client, string machine, string authorization)
    {
        using var response = await Program.Send(client, HttpMethod.Post, LabApi.Heartbeat(machine),
            authorization, Program.HeartbeatBody("applied", 1));
        Checks.Require(response.StatusCode == HttpStatusCode.NoContent, "Heartbeat was not accepted.");
    }

    private static async Task ReportAsync(HttpClient client, string authorization, UsbEvent report)
    {
        using var response = await Program.Send(client, HttpMethod.Post, LabApi.Events(report.Machine),
            authorization, JsonSerializer.Serialize(report, Program.WebJson));
        Checks.Require(response.StatusCode == HttpStatusCode.NoContent, "USB report was not accepted.");
    }

    private static async Task ExpectAsync(HttpStatusCode expected, HttpMethod method, string path,
        HttpClient client, string? authorization = null, string? json = null)
    {
        using var response = await Program.Send(client, method, path, authorization, json);
        Checks.Require(response.StatusCode == expected,
            $"{method} {path}: expected {(int)expected}, got {(int)response.StatusCode}.");
    }

    private static HttpClient Client(LabApi api) =>
        new(api, disposeHandler: false) { BaseAddress = new(LabApi.Origin) };

    private static void RequireOriginalState(string snapshot)
    {
        FleetRow[] rows = ReadRows(snapshot);
        Checks.Require(rows.Length == 2 && rows[0].Machine == "A" && rows[1].Machine == "B",
            "The persisted fleet did not contain both machines in order.");
        RequireRow(rows[0], Start.AddSeconds(30), "offline", "applied", 1, [],
            [AttachA, DetachA]);
        RequireRow(rows[1], Start.AddSeconds(60), "online", "applied", 1, ["B"], [AttachB]);
    }

    private static void RequireRow(FleetRow row, DateTime? contact, string status, string? state,
        int? version, string[] connected, UsbEvent[] history)
    {
        Checks.Require(row.LastContactUtc == contact && row.Status == status &&
            row.PolicyState == state && row.PolicyVersion == version &&
            row.Connected.SequenceEqual(connected) && row.History.SequenceEqual(history),
            $"Persisted machine {row.Machine} did not match the complete expected state.");
    }

    private static FleetRow[] ReadRows(string snapshot)
    {
        FleetRow[]? rows = JsonSerializer.Deserialize<FleetRow[]>(snapshot, Program.WebJson);
        if (rows is null)
            throw new InvalidOperationException("Fleet snapshot is invalid.");
        return rows;
    }

    private static void RequirePending(string queuePath, UsbEvent expected) =>
        RequirePending(new AgentQueue(queuePath, "A"), expected);

    private static void RequirePending(AgentQueue queue, UsbEvent expected)
    {
        UsbEvent[] pending = queue.Pending();
        Checks.Require(pending.Length == 1 && pending[0] == expected,
            "The queue did not retain exactly the expected pending report.");
    }

    private static string CreateOwnedRoot()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            string path = Path.Combine(Path.GetTempPath(), RootPrefix + Guid.NewGuid().ToString("N"));
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
                return path;
            }
        }
        throw new InvalidOperationException("Could not create a unique lab directory.");
    }

    private static bool IsOwnedRoot(string root)
    {
        try
        {
            if (!Path.IsPathFullyQualified(root))
                return false;
            string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            string parent = Path.GetDirectoryName(full) ?? string.Empty;
            string temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
            string name = Path.GetFileName(full);
            StringComparison comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            return string.Equals(parent, temp, comparison) &&
                name.StartsWith(RootPrefix, StringComparison.Ordinal) &&
                name.Length == RootPrefix.Length + 32 &&
                name[RootPrefix.Length..].All(char.IsAsciiHexDigit);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void TryDeleteOwnedRoot(string root)
    {
        if (!IsOwnedRoot(root))
            return;
        try
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed record ChildHandoff(string AuthorizationA, string AuthorizationB, string Transcript);

    private sealed record RestartRun(string Root, string Database, string QueuePath,
        int ChildProcessId, int ParentProcessId, string AuthorizationA, string AuthorizationB,
        string Transcript);
}
