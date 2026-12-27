using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;

internal static class LabChecks
{
    internal static async Task<int> Run()
    {
        string dir = Directory.CreateTempSubdirectory("central-https-").FullName;
        try
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=CentralLab", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var san = new SubjectAlternativeNameBuilder();
            san.AddIpAddress(IPAddress.Loopback);
            request.CertificateExtensions.Add(san.Build());
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection
                { new Oid("1.3.6.1.5.5.7.3.1") }, true));
            using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
            using var certificate = NamedKeyCertificate(generated);
            using var root = new X509Certificate2(certificate.RawData);
            Require(certificate.HasPrivateKey);
            Require(!root.HasPrivateKey);
            string tokenA = Secret();
            string tokenB = Secret();
            string viewerPassword = Secret();
            string viewerHash = new PasswordHasher<string>().HashPassword("viewer", viewerPassword);
            Require(viewerHash.Length == 84);
            var tls = new LabTls(IPAddress.Loopback, certificate, Digest(tokenA), Digest(tokenB),
                viewerHash, DateTime.UtcNow);
            Reject(() => (tls with { Address = IPAddress.Any }).Validate());
            Reject(() => (tls with { Address = IPAddress.Parse("203.0.113.1") }).Validate());
            Reject(() => (tls with { TokenDigestA = tls.TokenDigestB }).Validate());
            Reject(() => (tls with { TokenDigestA = tls.ViewerPasswordHash }).Validate());
            Reject(() => (tls with { TokenDigestA = "not-a-digest" }).Validate());
            Reject(() => (tls with { TokenDigestA = new string('a', 64) }).Validate());
            Reject(() => (tls with { ViewerPasswordHash = null! }).Validate());
            Reject(() => (tls with { ViewerPasswordHash = viewerPassword }).Validate());
            Reject(() => (tls with { ViewerPasswordHash = new string('A', 84) }).Validate());
            Reject(() => (tls with { ViewerPasswordHash = viewerHash[..^4] + "AB==" }).Validate());
            Reject(() => (tls with { ViewerPasswordHash = MutateHash(viewerHash, 0, 2) }).Validate());
            Reject(() => (tls with { ViewerPasswordHash = MutateHash(viewerHash, 4, 1) }).Validate());
            Reject(() => (tls with { ViewerPasswordHash = MutateHash(viewerHash, 8, 0x99) }).Validate());
            Reject(() => (tls with { ViewerPasswordHash = MutateHash(viewerHash, 12, 8) }).Validate());
            Reject(() => (tls with { EnrollmentIssuedUtc = DateTime.Now }).Validate());
            Reject(() => LabServer.Client(new Uri("http://127.0.0.1:12345"), root));
            Reject(() => DevicePresence.Validate(@"USB\VID_0001&PID_FFFF\*"));
            Console.WriteLine("PASS Q4 invalid listener, duplicate secrets, HTTP and wildcard device rejected");
            string db = Path.Combine(dir, "test.db");
            string viewer = Basic("viewer", viewerPassword);
            string a;
            string b;
            var queue = new AgentQueue(Path.Combine(dir, "queue"), "A");
            DateTime now = DateTime.UtcNow;
            var attach = new UsbEvent("A", "A", 1, 1, now.AddTicks(-now.Ticks % TimeSpan.TicksPerSecond),
                "attach", "observe", "ok", 1);
            await using (var server = await LocalHost.StartAsync(db, true, tls: tls))
            {
                using var client = LabServer.Client(server.Origin, root);
                using var health = await client.GetAsync("/health");
                Require(health.StatusCode == HttpStatusCode.NoContent);
                using var otherKey = RSA.Create(2048);
                var other = new CertificateRequest("CN=Other", otherKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                using var wrongRoot = other.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(2));
                using var wrong = LabServer.Client(server.Origin, wrongRoot);
                try
                {
                    using var unexpected = await wrong.GetAsync("/health");
                    throw new InvalidOperationException("Untrusted server accepted");
                }
                catch (HttpRequestException ex) when (ex.InnerException is System.Security.Authentication.AuthenticationException) { }
                Console.WriteLine("PASS Q4 trusted HTTPS and wrong issuer rejection");

                await Expect(client, HttpMethod.Get, LabApi.Fleet, LabApi.Viewer, null, HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Post, LabApi.Enrollment, null, Program.EnrollmentBody("A", LabApi.TokenA), HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Post, LabApi.Enrollment, null, Program.EnrollmentBody("A", tokenB), HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Post, LabApi.Enrollment, null, Program.EnrollmentBody("A", tls.TokenDigestA), HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Post, LabApi.Enrollment, null, Program.EnrollmentBody("A", "short"), HttpStatusCode.Unauthorized);
                string canary = "CANARY-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
                await ExpectRedacted(client, HttpMethod.Post, LabApi.Enrollment, null,
                    "{\"machine\":\"A\",\"token\":\"" + canary, HttpStatusCode.BadRequest, canary);
                await ExpectRedacted(client, HttpMethod.Post, LabApi.Enrollment, null,
                    Program.EnrollmentBody("A", canary), HttpStatusCode.Unauthorized, canary);
                await ExpectRedacted(client, HttpMethod.Post, LabApi.Enrollment, "Bearer " + canary,
                    Program.EnrollmentBody("A", tokenA), HttpStatusCode.Forbidden, canary);
                await ExpectRedacted(client, HttpMethod.Get, LabApi.Fleet, "Bearer " + canary, null,
                    HttpStatusCode.Unauthorized, canary);
                a = await Program.Enroll(client, "A", tokenA);
                b = await Program.Enroll(client, "B", tokenB);
                Require(a != b && a.Length == "Bearer ".Length + 64 && b.Length == "Bearer ".Length + 64);
                await ExpectRedacted(client, HttpMethod.Post, LabApi.Heartbeat("A"), a,
                    Program.HeartbeatBody(canary, 1), HttpStatusCode.BadRequest, canary);
                await Expect(client, HttpMethod.Post, LabApi.Enrollment, null, Program.EnrollmentBody("A", tokenA), HttpStatusCode.Unauthorized);
                string body = Program.HeartbeatBody("monitor", 1);
                string sample = "Basic " + Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes("viewer:q3"));
                await Expect(client, HttpMethod.Get, "/dashboard", sample, null, HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Post, LabApi.Heartbeat("A"), a,
                    Program.HeartbeatBody("applied", 1), HttpStatusCode.BadRequest);
                await Expect(client, HttpMethod.Post, LabApi.Events("A"), a,
                    JsonSerializer.Serialize(attach with { Decision = "allow" }, Program.WebJson), HttpStatusCode.BadRequest);
                await Expect(client, HttpMethod.Post, LabApi.Events("A"), a,
                    JsonSerializer.Serialize(attach with { Usb = "B" }, Program.WebJson), HttpStatusCode.BadRequest);
                await Expect(client, HttpMethod.Post, LabApi.Heartbeat("A"), b, body, HttpStatusCode.Forbidden);
                await Expect(client, HttpMethod.Post, LabApi.Heartbeat("A"), viewer, body, HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Get, LabApi.Fleet, a, null, HttpStatusCode.Forbidden);
                await Expect(client, HttpMethod.Get, LabApi.Fleet, viewer, null, HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Get, LabApi.Fleet, "Bearer " + viewerPassword, null, HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Get, LabApi.Fleet, "Bearer " + viewerHash, null, HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Get, "/dashboard", viewer, null, HttpStatusCode.OK);
                await Expect(client, HttpMethod.Get, "/dashboard", a, null, HttpStatusCode.Forbidden);
                await Expect(client, HttpMethod.Get, "/dashboard", "Bearer " + viewerPassword, null, HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Get, "/dashboard", Basic("operator", viewerPassword), null, HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Get, "/dashboard", Basic("viewer", viewerHash), null, HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Get, "/dashboard", Basic("viewer", "wrong"), null, HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Get, "/dashboard", "Basic not-base64", null, HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Post, LabApi.Heartbeat("A"), a, body, HttpStatusCode.NoContent);
                Console.WriteLine("PASS Q4 one-time identity, read-only roles and sample credential rejection");
                Require(await Program.Sender(client, a)(attach) == SendOutcome.Acknowledged);
                server.Revoke("B");
            }
            try
            {
                using var demo = LabStore.Open(db);
                throw new InvalidOperationException("Monitor store accepted in demo mode.");
            }
            catch (InvalidOperationException ex) when (ex.InnerException is InvalidOperationException) { }
            Console.WriteLine("PASS Q4 separate database and observation-only event validation");
            queue.Enqueue(attach);
            queue.Enqueue(attach with { EventId = 2, Kind = "detach", Decision = "none" });
            await using (var reopened = await LocalHost.StartAsync(db, false, clockOffset: TimeSpan.FromSeconds(90), tls: tls))
            {
                using var client = LabServer.Client(reopened.Origin, root);
                await Expect(client, HttpMethod.Get, "/dashboard", viewer, null, HttpStatusCode.OK);
                await Expect(client, HttpMethod.Get, "/dashboard", Basic("viewer", "wrong"), null, HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Post, LabApi.Heartbeat("B"), b, Program.HeartbeatBody("monitor", 1), HttpStatusCode.Unauthorized);
                await Expect(client, HttpMethod.Post, LabApi.Enrollment, null, Program.EnrollmentBody("B", tokenB), HttpStatusCode.Unauthorized);
                var recovered = new AgentQueue(Path.Combine(dir, "queue"), "A");
                Require((await recovered.DrainAsync(Program.Sender(client, a))).Acknowledged == 2);
                FleetRow[] rows = reopened.Snapshot();
                Require(rows[0].History.Length == 2 && rows[0].Connected.Length == 0 &&
                    rows[0].Status == "offline" && rows[1].History.Length == 0);
                Console.WriteLine("PASS Q4 SQLite restart, revocation, offline replay and ACK");
            }
            await CliRedaction(dir);
            await EnrollmentWindow(dir, tls, root, tokenA, tokenB);
            if (OperatingSystem.IsWindows())
                await AgentRestart(dir, tls, root, tokenB);
            await MigrationRehearsal(dir, tls);
            return 0;
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private static async Task EnrollmentWindow(string dir, LabTls tls, X509Certificate2 root,
        string tokenA, string tokenB)
    {
        string db = Path.Combine(dir, "window.db");
        DateTime issued = DateTime.UtcNow;
        var window = tls with { EnrollmentIssuedUtc = issued };
        await using (var future = await LocalHost.StartAsync(db, true, clockOffset: TimeSpan.FromMinutes(-1), tls: window))
        {
            using var client = LabServer.Client(future.Origin, root);
            await Expect(client, HttpMethod.Post, LabApi.Enrollment, null,
                Program.EnrollmentBody("A", tokenA), HttpStatusCode.Unauthorized);
        }
        await using (var open = await LocalHost.StartAsync(db, false, tls: window))
        {
            using var client = LabServer.Client(open.Origin, root);
            await Expect(client, HttpMethod.Post, LabApi.Enrollment, null,
                Program.EnrollmentBody("A", tokenB), HttpStatusCode.Unauthorized);
            await Expect(client, HttpMethod.Post, LabApi.Enrollment, null,
                Program.EnrollmentBody("A", tokenA), HttpStatusCode.OK);
        }
        await using (var expired = await LocalHost.StartAsync(db, false,
            clockOffset: TimeSpan.FromMinutes(LabTls.EnrollmentTtlMinutes), tls: window))
        {
            using var client = LabServer.Client(expired.Origin, root);
            await Expect(client, HttpMethod.Post, LabApi.Enrollment, null,
                Program.EnrollmentBody("B", tokenB), HttpStatusCode.Unauthorized);
        }
        await using (var reopened = await LocalHost.StartAsync(db, false,
            clockOffset: TimeSpan.FromMinutes(LabTls.EnrollmentTtlMinutes), tls: window))
        {
            using var client = LabServer.Client(reopened.Origin, root);
            await Expect(client, HttpMethod.Post, LabApi.Enrollment, null,
                Program.EnrollmentBody("B", tokenB), HttpStatusCode.Unauthorized);
        }
        Console.WriteLine("PASS Q4 enrollment window rejects future, wrong identity and expired boundary");

        string raceDb = Path.Combine(dir, "race.db");
        await using (var race = await LocalHost.StartAsync(raceDb, true, tls: window))
        {
            using var client = LabServer.Client(race.Origin, root);
            var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
                Program.Send(client, HttpMethod.Post, LabApi.Enrollment, null,
                    Program.EnrollmentBody("A", tokenA))));
            try
            {
                Require(responses.Count(r => r.StatusCode == HttpStatusCode.OK) == 1);
                Require(responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized) == 7);
                using var body = JsonDocument.Parse(await responses.Single(r => r.StatusCode == HttpStatusCode.OK)
                    .Content.ReadAsStringAsync());
                string credential = body.RootElement.GetProperty("credential").GetString()!;
                Require(credential.Length == 64 && credential.All(char.IsAsciiHexDigit));
            }
            finally
            {
                foreach (var response in responses)
                    response.Dispose();
            }
        }
        await using (var replay = await LocalHost.StartAsync(raceDb, false, tls: window))
        {
            using var client = LabServer.Client(replay.Origin, root);
            await Expect(client, HttpMethod.Post, LabApi.Enrollment, null,
                Program.EnrollmentBody("A", tokenA), HttpStatusCode.Unauthorized);
        }
        Console.WriteLine("PASS Q4 concurrent enrollment single success and no replay after restart");
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static async Task AgentRestart(string dir, LabTls tls, X509Certificate2 root, string tokenB)
    {
        string db = Path.Combine(dir, "agent.db");
        string config = Path.Combine(dir, "agent.json");
        string stop = Path.Combine(dir, "stop");
        File.WriteAllBytes(Path.Combine(dir, "server.cer"), root.RawData);
        File.WriteAllBytes(Path.Combine(dir, "enroll.bin"), ProtectedData.Protect(
            System.Text.Encoding.UTF8.GetBytes(tokenB), null, DataProtectionScope.CurrentUser));
        int port;
        await using (var first = await LocalHost.StartAsync(db, true, tls: tls))
        {
            port = first.Origin.Port;
            var agent = new LabAgent(first.Origin, "B", @"USB\VID_1234&PID_ABCD\SAMPLE123");
            File.WriteAllBytes(config, JsonSerializer.SerializeToUtf8Bytes(agent, Program.WebJson));
            Require(await LabAgent.Probe(first.Origin, Path.Combine(dir, "server.cer")) == 0);
            await SampleOnce(true);
        }
        await SampleOnce(false);
        var pending = new AgentQueue(Path.Combine(dir, "queue"), "B");
        Require(pending.Pending() is [{ EventId: 1, Kind: "attach" }, { EventId: 2, Kind: "detach" }]);
        await using var second = await LocalHost.StartAsync(db, false, port, tls: tls);
        await SampleOnce(false);
        FleetRow[] rows = second.Snapshot();
        var audit = new AgentQueue(Path.Combine(dir, "audit"), "B");
        Require(pending.Pending().Length == 0 && audit.Pending().Length == 2 &&
            audit.Pending().SequenceEqual(rows[1].History) && rows[0].History.Length == 0);
        Console.WriteLine("PASS Q4 agent DPAPI restart, synthetic PnP, offline queue and source audit");

        async Task SampleOnce(bool present)
        {
            File.Delete(stop);
            int code = await LabAgent.Run(config, _ =>
            {
                File.WriteAllText(stop, string.Empty);
                return present;
            });
            Require(code == 0);
        }
    }

    private static async Task MigrationRehearsal(string dir, LabTls tls)
    {
        DateTime t = new(2031, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        byte[] digestA = RandomNumberGenerator.GetBytes(32);
        string credentialB = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        byte[] digestB = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(credentialB));
        UsbEvent[] events =
        [
            new("A", "A", 1, 1, t, "attach", "observe", "ok", 1),
            new("B", "B", 1, 1, t.AddSeconds(1), "attach", "observe", "ok", 1),
            new("A", "A", 1, 2, t.AddSeconds(2), "detach", "none", "ok", 1),
            new("B", "B", 1, 2, t.AddSeconds(3), "detach", "none", "ok", 1),
            new("A", "A", 3, 3, t.AddSeconds(4), "attach", "observe", "failed", 1),
            new("B", "B", 3, 3, t.AddSeconds(5), "attach", "observe", "ok", 1)
        ];
        string sourcePath = Path.Combine(dir, "migration-source.db");
        using (var source = LabStore.Create(sourcePath, monitor: true))
        {
            source.ConsumeEnrollment("A", digestA);
            source.ConsumeEnrollment("B", digestB);
            source.RecordHeartbeat("A", t, "monitor", 1);
            source.RecordHeartbeat("B", t, "monitor", 1);
            source.Revoke("B");
            foreach (var report in events)
                Require(source.StoreEvent(report) == EventWriteResult.Stored);
        }
        byte[] sourceBefore = File.ReadAllBytes(sourcePath);

        string restorePath = Path.Combine(dir, "pre-migration-restore.db");
        Backup(sourcePath, restorePath);
        using (var restored = LabStore.Open(restorePath, monitor: true))
        {
            StoredMachine[] restoredMachines = restored.ReadMachines();
            Require(restoredMachines[0].EnrollmentConsumed && !restoredMachines[0].Revoked &&
                restoredMachines[0].CredentialDigest is { } restoredDigest && restoredDigest.SequenceEqual(digestA));
            Require(restoredMachines[1].EnrollmentConsumed && restoredMachines[1].Revoked &&
                restoredMachines[1].CredentialDigest is null);
            Require(restored.ReadEvents().SequenceEqual(events));
        }
        using (var restoredApi = new LabApi(restorePath, t, createDatabase: false, tls: tls))
        using (var restoredClient = new HttpClient(restoredApi, disposeHandler: false) { BaseAddress = new(LabApi.Origin) })
        {
            using var rejected = await Program.Send(restoredClient, HttpMethod.Post, LabApi.Heartbeat("B"),
                "Bearer " + credentialB, Program.HeartbeatBody("monitor", 1));
            Require(rejected.StatusCode == HttpStatusCode.Unauthorized);
        }

        string destinationPath = Path.Combine(dir, "migration-v3.db");
        using (var source = LabStore.Open(sourcePath, monitor: true))
        {
            using (var migrated = LabStore.MigrateMonitorCopy(source, destinationPath))
            {
                Require(migrated.ValidateMigratedFixture() == migrated);
                StoredMachine[] machines = migrated.ReadMachines();
                Require(machines.Length == 2);
                Require(machines[0].Machine == "A" && machines[0].EnrollmentConsumed && !machines[0].Revoked &&
                    machines[0].CredentialDigest is { Length: 32 } digest && digest.SequenceEqual(digestA) &&
                    machines[0].LastContactUtc == t && machines[0].PolicyState == "monitor" &&
                    machines[0].PolicyVersion == 1);
                Require(machines[1].Machine == "B" && machines[1].EnrollmentConsumed && machines[1].Revoked &&
                    machines[1].CredentialDigest is null && machines[1].LastContactUtc == t &&
                    machines[1].PolicyState == "monitor" && machines[1].PolicyVersion == 1);
                Require(migrated.ReadEvents().SequenceEqual(events));
                Require(migrated.StoreEvent(events[0]) == EventWriteResult.Retry);
                Require(migrated.StoreEvent(events[0] with { Audit = "failed" }) == EventWriteResult.Conflict);
                Require(migrated.ReadEvents().SequenceEqual(events));
                using (var connection = OpenSqlite(destinationPath, SqliteOpenMode.ReadWrite))
                {
                    using var version = connection.CreateCommand();
                    version.CommandText = "PRAGMA user_version;";
                    Require((long)version.ExecuteScalar()! == 3);
                    using var count = connection.CreateCommand();
                    count.CommandText = "SELECT count(*) FROM enrollment_windows;";
                    Require((long)count.ExecuteScalar()! == 0);
                }
                string v3Destination = Path.Combine(dir, "migration-v3-again.db");
                Throws(() => { using var leaked = LabStore.MigrateMonitorCopy(migrated, v3Destination); });
                Require(!File.Exists(v3Destination));
            }
            byte[] destinationBefore = File.ReadAllBytes(destinationPath);
            Throws(() => { using var leaked = LabStore.MigrateMonitorCopy(source, destinationPath); });
            Require(File.ReadAllBytes(destinationPath).SequenceEqual(destinationBefore));
        }
        Throws(() => { using var rejected = LabStore.Open(destinationPath, monitor: true); });
        Require(File.ReadAllBytes(sourcePath).SequenceEqual(sourceBefore));
        Console.WriteLine("PASS Q4 v2 to v3 migration, restore rejection and idempotent duplicate semantics");

        string nonMonitorPath = Path.Combine(dir, "migration-nonmonitor.db");
        using (var nonMonitor = LabStore.Create(nonMonitorPath, monitor: true))
        {
            Require(nonMonitor.StoreEvent(events[0] with { PolicyVersion = 2 }) == EventWriteResult.Stored);
        }
        string nonMonitorDestination = Path.Combine(dir, "migration-nonmonitor-v3.db");
        using (var nonMonitorSource = LabStore.Open(nonMonitorPath, monitor: true))
        {
            Throws(() => { using var leaked = LabStore.MigrateMonitorCopy(nonMonitorSource, nonMonitorDestination); });
        }

        string unknownPath = Path.Combine(dir, "unknown-version.db");
        File.Copy(sourcePath, unknownPath);
        using (var connection = OpenSqlite(unknownPath, SqliteOpenMode.ReadWrite))
        {
            using var pragma = connection.CreateCommand();
            pragma.CommandText = "PRAGMA user_version = 99;";
            pragma.ExecuteNonQuery();
        }
        Throws(() => { using var rejected = LabStore.Open(unknownPath, monitor: true); });
        Throws(() => { using var rejected = LabStore.Open(unknownPath, monitor: false); });

        string rollbackSourcePath = Path.Combine(dir, "rollback-source.db");
        using (var rollback = LabStore.Create(rollbackSourcePath, monitor: true))
        {
            rollback.ConsumeEnrollment("A", RandomNumberGenerator.GetBytes(32));
            rollback.ConsumeEnrollment("B", RandomNumberGenerator.GetBytes(32));
            rollback.Revoke("B");
            Require(rollback.StoreEvent(events[0]) == EventWriteResult.Stored);
        }
        using (var connection = OpenSqlite(rollbackSourcePath, SqliteOpenMode.ReadWrite))
        {
            using var corrupt = connection.CreateCommand();
            corrupt.CommandText = "UPDATE events SET occurred_utc = '0000-13-45T99:99:99Z' WHERE machine = 'A' AND event_id = 1;";
            Require(corrupt.ExecuteNonQuery() == 1);
        }
        string rollbackDestination = Path.Combine(dir, "rollback-v3.db");
        using (var rollbackSource = LabStore.Open(rollbackSourcePath, monitor: true))
            Throws(() => { using var leaked = LabStore.MigrateMonitorCopy(rollbackSource, rollbackDestination); });
        using (var connection = OpenSqlite(rollbackDestination, SqliteOpenMode.ReadWrite))
        {
            using var version = connection.CreateCommand();
            version.CommandText = "PRAGMA user_version;";
            Require((long)version.ExecuteScalar()! == 2);
            using var table = connection.CreateCommand();
            table.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'enrollment_windows';";
            Require((long)table.ExecuteScalar()! == 0);
        }
        Console.WriteLine("PASS Q4 v2 to v3 migration rollback keeps version 2 without DDL");
    }

    private static async Task CliRedaction(string dir)
    {
        string canary = "CANARY-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        await AssertCliFailure("server", canary, "--q4-server", Path.Combine(dir, canary + "-server.json"));
        await AssertCliFailure("agent", canary, "--q4-agent", Path.Combine(dir, canary + "-agent.json"));
        await AssertCliFailure("probe", canary, "--q4-probe",
            "https://127.0.0.1:12345/" + canary, Path.Combine(dir, canary + ".cer"));
        await AssertCliFailure("revoke", canary, "--q4-revoke", Path.Combine(dir, canary + ".db"), "A");
        Console.WriteLine("PASS Q4 CLI failures expose only fixed allowlisted output");
    }

    private static async Task AssertCliFailure(string operation, string canary, params string[] args)
    {
        TextWriter originalOut = Console.Out;
        TextWriter originalError = Console.Error;
        var output = new StringWriter();
        var error = new StringWriter();
        Console.SetOut(output);
        Console.SetError(error);
        try
        {
            int code = await Program.Dispatch(args);
            string stdout = output.ToString();
            string stderr = error.ToString();
            Require(code == 1);
            Require(stdout.Length == 0);
            Require(stderr == $"{operation} failed{Environment.NewLine}");
            Require(!stdout.Contains(canary, StringComparison.Ordinal));
            Require(!stderr.Contains(canary, StringComparison.Ordinal));
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
    }

    private static async Task ExpectRedacted(HttpClient client, HttpMethod method, string path,
        string? auth, string? body, HttpStatusCode expected, string canary)
    {
        using var response = await Program.Send(client, method, path, auth, body);
        if (response.StatusCode != expected)
            throw new InvalidOperationException($"{method} {path} expected {expected}, got {response.StatusCode}");
        string text = await response.Content.ReadAsStringAsync();
        Require(!text.Contains(canary, StringComparison.Ordinal));
        if (expected != HttpStatusCode.OK)
            Require(text.Length == 0);
    }

    private static X509Certificate2 NamedKeyCertificate(X509Certificate2 generated)
    {
        if (!OperatingSystem.IsWindows())
            return generated;
        string password = Secret();
        byte[] pfx = generated.Export(X509ContentType.Pfx, password);
        try
        {
            try
            {
                return new X509Certificate2(pfx, password, X509KeyStorageFlags.UserKeySet);
            }
            catch (CryptographicException ex) when (ex.HResult == unchecked((int)0x80070002))
            {
                throw new InvalidOperationException(
                    "Q4 Windows certificate fixture unavailable: a loaded user profile is required.");
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pfx);
        }
    }

    private static void Backup(string sourcePath, string destinationPath)
    {
        using var source = OpenSqlite(sourcePath, SqliteOpenMode.ReadWrite);
        using var destination = OpenSqlite(destinationPath, SqliteOpenMode.ReadWriteCreate);
        source.BackupDatabase(destination);
    }

    private static SqliteConnection OpenSqlite(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false,
            ForeignKeys = true
        }.ToString());
        connection.Open();
        return connection;
    }

    private static void Throws(Action action)
    {
        try
        {
            action();
        }
        catch (InvalidOperationException)
        {
            return;
        }
        throw new InvalidOperationException("Invalid operation was accepted.");
    }

    private static string Secret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private static string Digest(string token) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));

    private static string Basic(string user, string password) =>
        "Basic " + Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(user + ":" + password));

    private static string MutateHash(string hash, int index, byte value)
    {
        byte[] bytes = Convert.FromBase64String(hash);
        bytes[index] = value;
        return Convert.ToBase64String(bytes);
    }

    private static async Task Expect(HttpClient client, HttpMethod method, string path,
        string? auth, string? body, HttpStatusCode expected)
    {
        using var response = await Program.Send(client, method, path, auth, body);
        if (response.StatusCode != expected)
            throw new InvalidOperationException($"{method} {path} expected {expected}, got {response.StatusCode}");
    }

    private static void Reject(Action action)
    {
        try
        {
            action();
        }
        catch (ArgumentException)
        {
            return;
        }
        throw new InvalidOperationException("Invalid input accepted.");
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException("Q4 check failed.");
    }
}
