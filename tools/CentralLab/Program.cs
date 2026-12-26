using System.Net;
using System.Text;
using System.Text.Json;

internal static class Program
{
    internal static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static async Task<int> Main(string[] args)
    {
        if (args is ["--test"])
            return await Checks.Run();

        using var api = new LabApi();
        using var client = new HttpClient(api, disposeHandler: false) { BaseAddress = new(LabApi.Origin) };
        string queueRoot = Path.Combine(Path.GetTempPath(), "central-lab-" + Guid.NewGuid().ToString("N"));
        try
        {
            string a = await Enroll(client, "A", LabApi.TokenA);
            string b = await Enroll(client, "B", LabApi.TokenB);

            await Beat("A", a);
            await ShowFleet("Chỉ máy A đã liên hệ");
            api.Advance(LabApi.CadenceSeconds);
            await Beat("A", a);
            await Beat("B", b);
            var attached = new UsbEvent("A", "A", 7, 1, api.UtcNow, "attach", "allow", "ok", 1);
            await Report(attached, a);
            await Report(new UsbEvent("B", "B", 8, 1, api.UtcNow, "attach", "deny", "failed", 1), b);
            await ShowFleet("Hai máy đã gửi sự kiện gắn USB");
            api.Advance(LabApi.CadenceSeconds);
            var queued = new UsbEvent("A", "A", 7, 2, api.UtcNow, "detach", "none", "ok", 1);
            await Beat("B", b);
            api.Advance(2 * LabApi.CadenceSeconds);
            new AgentQueue(queueRoot, "A").Enqueue(queued);
            var queue = new AgentQueue(queueRoot, "A");
            await ShowFleet("A mất kết nối, bản ghi rút USB đang chờ gửi");
            Console.WriteLine($"Hàng đợi A trước khi gửi: {queue.Pending().Length} bản ghi chờ");
            var sender = Sender(client, a);
            // The API accepts the head report, but the agent never records the acknowledgement.
            SendOutcome? firstSend = null;
            var lostAck = await queue.DrainAsync(async report =>
            {
                SendOutcome actual = await sender(report);
                firstSend = actual;
                return actual == SendOutcome.Acknowledged ? SendOutcome.Failed : actual;
            });
            if (firstSend != SendOutcome.Acknowledged || lostAck != new DrainReport(0, 1, SendOutcome.Failed) ||
                queue.Pending().Length != 1)
                throw new InvalidOperationException("Lost acknowledgement was not retained.");
            Console.WriteLine($"Hàng đợi A sau khi mất ACK: {queue.Pending().Length} bản ghi chờ");
            queue = new AgentQueue(queueRoot, "A");
            var drained = await queue.DrainAsync(sender);
            if (drained != new DrainReport(1, 0, null) || queue.Pending().Length != 0)
                throw new InvalidOperationException("Queued report was not drained exactly once.");
            Console.WriteLine($"Hàng đợi A sau khi gửi lại: {drained.Remaining} bản ghi chờ");
            await ShowFleet("A gửi bù sau khi mất ACK, chưa có heartbeat mới");
            await Beat("A", a);
            await ShowFleet("A đã kết nối lại");
            return 0;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("Demo failed.");
            return 1;
        }
        finally
        {
            TryDelete(queueRoot);
        }

        static void TryDelete(string path)
        {
            try
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        async Task Beat(string machine, string authorization)
        {
            using var response = await Send(client, HttpMethod.Post, LabApi.Heartbeat(machine),
                authorization, HeartbeatBody("applied", 1));
            response.EnsureSuccessStatusCode();
        }

        async Task Report(UsbEvent report, string authorization)
        {
            if (await Sender(client, authorization)(report) != SendOutcome.Acknowledged)
                throw new InvalidOperationException("Report was not accepted.");
        }

        async Task ShowFleet(string label)
        {
            Console.WriteLine($"\n{api.UtcNow:HH:mm:ss} UTC | {label}");
            Console.Write(Dashboard(await FleetSnapshot(client)));
        }
    }

    internal static string Dashboard(string snapshot)
    {
        var output = new StringBuilder();
        foreach (var row in JsonSerializer.Deserialize<FleetRow[]>(snapshot, WebJson)!)
        {
            string contact = row.LastContactUtc?.ToString("u") ?? "chưa có";
            string policy = row.PolicyVersion is null ? "chưa rõ" : $"v{row.PolicyVersion} {row.PolicyState}";
            string devices = row.Connected.Length == 0 ? "—" : string.Join(", ", row.Connected);
            output.AppendLine($"Máy {row.Machine} | {row.Status} | Liên hệ {contact} | Chính sách {policy} | USB ghi nhận {devices}");
            foreach (var e in row.History)
                output.AppendLine($"  {e.OccurredUtc:u}  #{e.EventId}  USB {e.Usb}  phiên {e.Session}  {e.Kind}  {e.Decision}  audit={e.Audit}  v{e.PolicyVersion}");
        }
        return output.ToString();
    }

    internal static string EnrollmentBody(string machine, string token) =>
        JsonSerializer.Serialize(new { machine, token });

    internal static string HeartbeatBody(string policyState, int policyVersion) =>
        JsonSerializer.Serialize(new { policyState, policyVersion });

    internal static async Task<string> Enroll(HttpClient client, string machine, string token)
    {
        using var response = await Send(client, HttpMethod.Post, LabApi.Enrollment,
            json: EnrollmentBody(machine, token));
        if (response.StatusCode != HttpStatusCode.OK)
            throw new InvalidOperationException("Enrollment failed.");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        string? credential = body.RootElement.GetProperty("credential").GetString();
        if (string.IsNullOrEmpty(credential))
            throw new InvalidOperationException("No credential was issued.");
        return "Bearer " + credential;
    }

    internal static async Task<string> FleetSnapshot(HttpClient client)
    {
        using var response = await Send(client, HttpMethod.Get, LabApi.Fleet, LabApi.Viewer);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    internal static async Task<HttpResponseMessage> Send(
        HttpClient client, HttpMethod method, string path, string? authorization = null, string? json = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (authorization is not null && !request.Headers.TryAddWithoutValidation("Authorization", authorization))
            throw new InvalidOperationException("Could not attach the test Authorization header.");
        if (json is not null)
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return await client.SendAsync(request);
    }

    internal static Func<UsbEvent, Task<SendOutcome>> Sender(HttpClient client, string authorization) =>
        async report =>
        {
            using var response = await Send(client, HttpMethod.Post, LabApi.Events(report.Machine),
                authorization, JsonSerializer.Serialize(report, WebJson));
            return response.StatusCode switch
            {
                HttpStatusCode.NoContent => SendOutcome.Acknowledged,
                HttpStatusCode.Conflict or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    => SendOutcome.Rejected,
                _ => SendOutcome.Failed
            };
        };
}
