using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

internal static class LocalChecks
{
    internal static async Task Before(HttpClient client)
    {
        var failures = new List<string>();
        await CheckDenied(client, failures);
        await CheckDashboard(client, failures);
        await CheckFleet(client, failures, detached: false);
        Report("before", failures);
    }

    internal static async Task After(HttpClient client)
    {
        var failures = new List<string>();
        await CheckDashboard(client, failures);
        await CheckFleet(client, failures, detached: true);
        Report("after", failures);
    }

    private static async Task CheckDenied(HttpClient client, List<string> failures)
    {
        await Expect(client, failures, "anonymous dashboard", HttpMethod.Get, "/dashboard", null, null, HttpStatusCode.Unauthorized);
        await Expect(client, failures, "wrong bearer dashboard", HttpMethod.Get, "/dashboard", "Bearer wrong", null, HttpStatusCode.Unauthorized);
        await Expect(client, failures, "viewer events", HttpMethod.Post, LabApi.Events("A"), LabApi.Viewer, "{}", HttpStatusCode.Forbidden);
        await Expect(client, failures, "viewer heartbeat", HttpMethod.Post, LabApi.Heartbeat("A"), LabApi.Viewer, "{}", HttpStatusCode.Forbidden);
        await Expect(client, failures, "viewer enroll", HttpMethod.Post, LabApi.Enrollment, LabApi.Viewer, "{}", HttpStatusCode.Forbidden);
        await Expect(client, failures, "viewer dashboard post", HttpMethod.Post, "/dashboard", LabApi.Viewer, "{}", HttpStatusCode.NotFound);
        await Expect(client, failures, "agent wrong auth heartbeat", HttpMethod.Post, LabApi.Heartbeat("A"), "Bearer wrong", "{}", HttpStatusCode.Unauthorized);
        await Expect(client, failures, "unsupported policy", HttpMethod.Post, "/v1/policy", LabApi.Viewer, "{}", HttpStatusCode.NotFound);
        await Expect(client, failures, "reused A token", HttpMethod.Post, LabApi.Enrollment, null,
            Program.EnrollmentBody("A", LabApi.TokenA), HttpStatusCode.Unauthorized);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/dashboard");
        request.Headers.TryAddWithoutValidation("Authorization", LabApi.Viewer);
        request.Headers.Host = "other.invalid";
        using var response = await client.SendAsync(request);
        if (response.StatusCode != HttpStatusCode.BadRequest)
            failures.Add($"wrong host returned {(int)response.StatusCode}, expected 400");
    }

    private static async Task CheckDashboard(HttpClient client, List<string> failures)
    {
        using var response = await Program.Send(client, HttpMethod.Get, "/dashboard", LabApi.Viewer);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            failures.Add($"dashboard returned {(int)response.StatusCode}, expected 200");
            return;
        }
        if (response.Content.Headers.ContentType?.MediaType != "text/html")
            failures.Add("dashboard content type is not text/html");
        string html = await response.Content.ReadAsStringAsync();
        string text = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", string.Empty));
        string snapshot = await Program.FleetSnapshot(client);
        string expected = Program.Dashboard(snapshot);
        if (!SameDashboard(text, expected))
            failures.Add("dashboard text does not match fleet snapshot");
        if (text.Contains("Authorization", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Bearer", StringComparison.OrdinalIgnoreCase) ||
            text.Contains(LabApi.TokenA, StringComparison.Ordinal) ||
            text.Contains(LabApi.TokenB, StringComparison.Ordinal))
            failures.Add("dashboard exposes authorization or token fields");
    }

    private static bool SameDashboard(string actual, string expected)
    {
        static string Normalize(string value) =>
            Regex.Replace(value, @"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}Z", "<utc>");
        string normalizedExpected = Normalize(expected).Trim();
        return normalizedExpected.Length > 0 &&
            Normalize(actual).Contains(normalizedExpected, StringComparison.Ordinal);
    }

    private static async Task CheckFleet(HttpClient client, List<string> failures, bool detached)
    {
        var rows = JsonSerializer.Deserialize<FleetRow[]>(
            await Program.FleetSnapshot(client), Program.WebJson)!;
        if (rows.Length != 2)
        {
            failures.Add($"fleet has {rows.Length} machines, expected 2");
            return;
        }
        foreach (var row in rows)
        {
            string expectedStatus = detached && row.Machine == "B" ? "offline" : "online";
            if (row.Status != expectedStatus)
                failures.Add($"machine {row.Machine} status {row.Status}, expected {expectedStatus}");
            if (row.LastContactUtc is not { Kind: DateTimeKind.Utc })
                failures.Add($"machine {row.Machine} last contact is not UTC");
            foreach (var e in row.History)
            {
                if (e.Usb != row.Machine)
                    failures.Add($"machine {row.Machine} history event #{e.EventId} has USB {e.Usb}");
            }
        }
        var a = rows.Single(r => r.Machine == "A");
        var b = rows.Single(r => r.Machine == "B");
        if (a.PolicyState != "applied" || a.PolicyVersion != 1)
            failures.Add("machine A policy is not applied v1");
        if (b.PolicyState != "pending" || b.PolicyVersion != 2)
            failures.Add("machine B policy is not pending v2");

        var expectedA = detached
            ? new[] { "A:7:1:attach:allow:ok", "A:7:2:detach:none:ok" }
            : new[] { "A:7:1:attach:allow:ok" };
        var expectedB = new[] { "B:8:1:attach:deny:failed" };
        CompareHistory(failures, "A", a.History, expectedA);
        CompareHistory(failures, "B", b.History, expectedB);

        string expectedConnectedA = detached ? "" : "A";
        if (string.Join(",", a.Connected) != expectedConnectedA)
            failures.Add($"machine A connected [{string.Join(",", a.Connected)}], expected [{expectedConnectedA}]");
        if (string.Join(",", b.Connected) != "B")
            failures.Add($"machine B connected [{string.Join(",", b.Connected)}], expected [B]");
    }

    private static void CompareHistory(List<string> failures, string machine, UsbEvent[] history, string[] expected)
    {
        string[] actual = history
            .Select(e => $"{e.Machine}:{e.Session}:{e.EventId}:{e.Kind}:{e.Decision}:{e.Audit}")
            .ToArray();
        if (!actual.SequenceEqual(expected))
            failures.Add($"machine {machine} history [{string.Join(",", actual)}], expected [{string.Join(",", expected)}]");
    }

    private static async Task Expect(HttpClient client, List<string> failures, string name,
        HttpMethod method, string path, string? authorization, string? json, HttpStatusCode expected)
    {
        using var response = await Program.Send(client, method, path, authorization, json);
        if (response.StatusCode != expected)
            failures.Add($"{name} returned {(int)response.StatusCode}, expected {(int)expected}");
    }

    private static void Report(string phase, List<string> failures)
    {
        if (failures.Count == 0)
        {
            Console.WriteLine($"PASS local checks {phase}");
            return;
        }
        foreach (string failure in failures)
            Console.Error.WriteLine($"FAIL local checks {phase}: {failure}");
        throw new InvalidOperationException($"Local checks failed in {phase} phase.");
    }
}
