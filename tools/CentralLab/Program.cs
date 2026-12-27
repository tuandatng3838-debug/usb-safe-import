using System.Net;
using System.Text;
using System.Text.Json;

internal static class Program
{
    internal static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static Task<int> Main(string[] args) => Dispatch(args);

    internal static async Task<int> Dispatch(string[] args)
    {
        if (args is ["--q4-test"])
            return await LabChecks.Run();
        if (args is ["--q4-probe", var origin, var certificate])
            return await RunQ4("probe", () =>
            {
                if (!Uri.TryCreate(origin, UriKind.Absolute, out Uri? uri))
                    throw new InvalidOperationException("invalid probe origin.");
                return LabAgent.Probe(uri, certificate);
            });
        if (args is ["--q4-server", var server])
            return await RunQ4("server", () => LabServer.Run(server));
        if (args is ["--q4-revoke", var database, var id] && id is "A" or "B")
            return await RunQ4("revoke", () =>
            {
                using var store = LabStore.Open(database, monitor: true);
                store.Revoke(id);
                return Task.FromResult(0);
            });
        if (args is ["--q4-agent", var config])
            return await RunQ4("agent", () => LabAgent.Run(config));
        if (args is ["--test"])
            return await Checks.Run();
        if (args is ["--restart-child"])
            return await RestartChecks.RunChildAsync();
        if (args is ["--local-test"])
            return await LocalRun.Run(interactive: false);
        if (args is ["--local"])
            return await LocalRun.Run(interactive: true);
        if (args is ["--local-agent", var machine] && machine is "A" or "B")
            return await LocalRun.RunAgentAsync(machine);
        return await RestartChecks.RunDemoAsync();
    }

    internal static async Task<int> RunQ4(string operation, Func<Task<int>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception)
        {
            Console.Error.WriteLine($"{SafeQ4Operation(operation)} failed");
            return 1;
        }
    }

    private static string SafeQ4Operation(string operation) => operation switch
    {
        "server" => "server",
        "probe" => "probe",
        "agent" => "agent",
        "revoke" => "revoke",
        _ => "q4"
    };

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

    internal static Func<UsbEvent, Task<SendOutcome>> Sender(
        HttpClient client, string authorization, Action<HttpStatusCode>? observe = null) =>
        async report =>
        {
            using var response = await Send(client, HttpMethod.Post, LabApi.Events(report.Machine),
                authorization, JsonSerializer.Serialize(report, WebJson));
            observe?.Invoke(response.StatusCode);
            return response.StatusCode switch
            {
                HttpStatusCode.NoContent => SendOutcome.Acknowledged,
                HttpStatusCode.Conflict or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    => SendOutcome.Rejected,
                _ => SendOutcome.Failed
            };
        };
}
