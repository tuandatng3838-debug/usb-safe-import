using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

internal sealed record LabAgent(Uri Origin, string Machine, string InstanceId)
{
    internal static async Task<int> Probe(Uri origin, string certificate)
    {
        if (!LabServer.IsValidOrigin(origin))
            throw new ArgumentException("Expected an HTTPS IPv4 lab origin.");
        using var root = new X509Certificate2(certificate);
        using var client = LabServer.Client(origin, root);
        using var response = await client.GetAsync("/health");
        Console.WriteLine($"{DateTime.UtcNow:o} probe {(int)response.StatusCode}");
        return response.StatusCode == HttpStatusCode.NoContent ? 0 : 1;
    }

    internal static async Task<int> Run(string path, Func<string, bool>? sample = null)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();
        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var config = JsonSerializer.Deserialize<LabAgent>(File.ReadAllBytes(path), Program.WebJson)!;
        if (config.Machine is not ("A" or "B"))
            throw new ArgumentException("Unknown machine.");
        DevicePresence.Validate(config.InstanceId);
        string machine = config.Machine;
        using var lease = File.Open(Path.Combine(directory, "agent.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        var queue = new AgentQueue(Path.Combine(directory, "queue"), machine);
        var audit = new AgentQueue(Path.Combine(directory, "audit"), machine);
        using var root = new X509Certificate2(Path.Combine(directory, "server.cer"));
        using var client = LabServer.Client(config.Origin, root);
        string credential = Path.Combine(directory, "credential.bin");
        string ticket = Path.Combine(directory, "enroll.bin");
        string authorization;
        if (!File.Exists(credential))
        {
            string token = Unprotect(ticket);
            authorization = await Program.Enroll(client, machine, token);
            File.WriteAllBytes(credential, ProtectedData.Protect(
                System.Text.Encoding.UTF8.GetBytes(authorization), null, DataProtectionScope.CurrentUser));
            File.Delete(ticket);
        }
        else
        {
            authorization = Unprotect(credential);
        }

        // Recover a crash between writing the source audit and publishing to the outbox.
        // Replaying the last committed ID also exercises the API's idempotent ACK.
        UsbEvent? last = audit.Pending().MaxBy(e => e.EventId);
        if (last is not null)
            queue.Enqueue(last);
        var send = Program.Sender(client, authorization);
        DateTime nextHeartbeat = DateTime.MinValue;
        Task<bool> upload = Task.FromResult(true);
        while (!File.Exists(Path.Combine(directory, "stop")))
        {
            bool present = (sample ?? DevicePresence.IsPresent)(config.InstanceId);
            if (present != (last?.Kind == "attach"))
            {
                int id = checked((last?.EventId ?? 0) + 1);
                DateTime now = DateTime.UtcNow;
                DateTime utc = new(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, DateTimeKind.Utc);
                last = audit.Enqueue(new UsbEvent(machine, machine, present ? id : last!.Session,
                    id, utc, present ? "attach" : "detach", present ? "observe" : "none", "ok", 1));
                queue.Enqueue(last);
                Console.WriteLine($"{utc:o} {machine} PnP {last.Kind} #{id} session={last.Session} audit=ok");
            }

            // A timed-out HTTPS request must not pause PnP sampling during an outage.
            if (upload.IsCompleted)
            {
                if (!await upload)
                    return 1;
                upload = UploadAsync();
            }
            await Task.Delay(1000);
        }
        return await upload ? 0 : 1;

        async Task<bool> UploadAsync()
        {
            try
            {
                if (DateTime.UtcNow >= nextHeartbeat)
                {
                    nextHeartbeat = DateTime.UtcNow.AddSeconds(LabApi.CadenceSeconds);
                    using var response = await Program.Send(client, HttpMethod.Post, LabApi.Heartbeat(machine),
                        authorization, Program.HeartbeatBody("monitor", 1));
                    Console.WriteLine($"{DateTime.UtcNow:o} {machine} heartbeat {(int)response.StatusCode}");
                    if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                        return false;
                }
                var result = await queue.DrainAsync(send);
                if (result.Acknowledged > 0 || result.Remaining > 0)
                    Console.WriteLine($"{DateTime.UtcNow:o} {machine} ACK={result.Acknowledged} pending={result.Remaining}");
                return result.Stopped != SendOutcome.Rejected;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                Console.WriteLine($"{DateTime.UtcNow:o} {machine} transport unavailable, retaining queue");
                return true;
            }
        }

        static string Unprotect(string file) => System.Text.Encoding.UTF8.GetString(
            ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser));
    }
}
