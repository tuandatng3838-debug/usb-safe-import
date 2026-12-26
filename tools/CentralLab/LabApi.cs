using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

internal sealed class LabApi : HttpMessageHandler
{
    internal const string Origin = "http://lab.invalid";
    internal const string Enrollment = "/v1/enroll";
    internal const string Fleet = "/v1/fleet";
    internal const string TokenA = "synthetic-enrollment-a";
    internal const string TokenB = "synthetic-enrollment-b";
    internal const string Viewer = "Bearer synthetic-viewer";
    internal const int CadenceSeconds = 30;
    internal const int OfflineSeconds = 3 * CadenceSeconds;

    internal DateTime UtcNow { get; private set; } = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly Machine[] machines = [new("A", TokenA), new("B", TokenB)];

    internal static string Heartbeat(string machine) => $"/v1/machines/{machine}/heartbeat";
    internal static string Events(string machine) => $"/v1/machines/{machine}/events";
    internal void Advance(int seconds) => UtcNow = UtcNow.AddSeconds(seconds);
    internal void Revoke(string machine) => machines.Single(m => m.Id == machine).Authorization = null;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is not { } uri || uri.GetLeftPart(UriPartial.Authority) != Origin ||
            uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
            return Status(HttpStatusCode.NotFound);

        string path = uri.PathAndQuery;
        if (request.Method == HttpMethod.Post && path == Enrollment)
        {
            if (request.Headers.Contains("Authorization"))
                return Status(HttpStatusCode.Forbidden);

            var fields = await ReadFields(request.Content, cancellationToken);
            if (fields is not { Count: 2 } || !fields.TryGetValue("machine", out var id) ||
                id is not string machineId || !fields.TryGetValue("token", out var value) ||
                value is not string token)
                return Status(HttpStatusCode.BadRequest);

            var machine = machines.FirstOrDefault(m => m.Id == machineId && m.Token == token);
            if (machine is null)
                return Status(HttpStatusCode.Unauthorized);

            string credential = Guid.NewGuid().ToString("N");
            machine.Authorization = "Bearer " + credential;
            machine.Token = null;
            return Json(new { credential });
        }

        string? authorization = ReadAuthorization(request);
        var agent = machines.FirstOrDefault(m => m.Authorization is not null && m.Authorization == authorization);

        if (request.Method == HttpMethod.Get && path == Fleet)
        {
            if (authorization != Viewer)
                return Status(agent is null ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden);

            return Json(machines.Select(m => m.Snapshot(UtcNow)).ToArray());
        }

        var target = machines.FirstOrDefault(m => path == Heartbeat(m.Id) || path == Events(m.Id));
        if (request.Method == HttpMethod.Post && target is not null)
        {
            if (authorization == Viewer)
                return Status(HttpStatusCode.Forbidden);
            if (agent is null)
                return Status(HttpStatusCode.Unauthorized);
            if (agent != target)
                return Status(HttpStatusCode.Forbidden);

            var fields = await ReadFields(request.Content, cancellationToken);
            if (path == Events(target.Id))
            {
                var report = UsbEvent.Parse(fields, target.Id, UtcNow);
                if (report is null)
                    return Status(HttpStatusCode.BadRequest);

                if (target.Events.TryGetValue(report.EventId, out var previous) && previous != report)
                    return Status(HttpStatusCode.Conflict);

                target.Events.TryAdd(report.EventId, report);
                return Status(HttpStatusCode.NoContent);
            }

            if (fields is not { Count: 2 } || !fields.TryGetValue("policyState", out var stateValue) ||
                stateValue is not string state || state is not ("applied" or "pending") ||
                !fields.TryGetValue("policyVersion", out var versionValue) ||
                versionValue is not int version || version is not (1 or 2))
                return Status(HttpStatusCode.BadRequest);

            target.PolicyState = state;
            target.PolicyVersion = version;
            target.LastContactUtc = UtcNow;
            return Status(HttpStatusCode.NoContent);
        }

        return Status(HttpStatusCode.NotFound);
    }

    private static string? ReadAuthorization(HttpRequestMessage request)
    {
        if (!request.Headers.TryGetValues("Authorization", out var values))
            return null;
        var headers = values.ToArray();
        return headers.Length == 1 ? headers[0] : null;
    }

    // Requests are flat objects with only string or integer values.
    private static async Task<Dictionary<string, object>?> ReadFields(
        HttpContent? content, CancellationToken cancellationToken)
    {
        if (content is null)
            return null;

        byte[] bytes = await content.ReadAsByteArrayAsync(cancellationToken);
        try
        {
            using var document = JsonDocument.Parse(bytes);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            var fields = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                // Decode names and strings explicitly; the parser can defer Unicode validation.
                string name = property.Name;
                object? value = property.Value.ValueKind switch
                {
                    JsonValueKind.String => property.Value.GetString(),
                    JsonValueKind.Number when property.Value.TryGetInt32(out int number) => number,
                    _ => null
                };
                if (value is null || !fields.TryAdd(name, value))
                    return null;
            }
            return fields;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or DecoderFallbackException)
        {
            return null;
        }
    }

    private static HttpResponseMessage Status(HttpStatusCode code) => new(code);

    private static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(value)
    };

    private sealed class Machine(string id, string token)
    {
        internal string Id { get; } = id;
        internal string? Token { get; set; } = token;
        internal string? Authorization { get; set; }
        internal DateTime? LastContactUtc { get; set; }
        internal string? PolicyState { get; set; }
        internal int? PolicyVersion { get; set; }
        internal Dictionary<int, UsbEvent> Events { get; } = new();

        internal FleetRow Snapshot(DateTime now)
        {
            string status = LastContactUtc is not DateTime last ? "never-seen" :
                (now - last).TotalSeconds >= OfflineSeconds ? "offline" : "online";
            var history = Events.Values.OrderBy(e => e.OccurredUtc).ThenBy(e => e.EventId).ToArray();
            // Replay in occurrence order. An old session cannot detach a newer one.
            var active = new Dictionary<string, int>();
            foreach (var e in history)
            {
                if (e.Kind == "attach")
                    active[e.Usb] = e.Session;
                else if (active.GetValueOrDefault(e.Usb) == e.Session)
                    active.Remove(e.Usb);
            }
            return new FleetRow(Id, LastContactUtc, status, PolicyState, PolicyVersion,
                active.Keys.Order(StringComparer.Ordinal).ToArray(), history);
        }
    }
}

internal sealed record FleetRow(string Machine, DateTime? LastContactUtc, string Status,
    string? PolicyState, int? PolicyVersion, string[] Connected, UsbEvent[] History);

internal sealed record UsbEvent(string Machine, string Usb, int Session, int EventId,
    DateTime OccurredUtc, string Kind, string Decision, string Audit, int PolicyVersion)
{
    internal static UsbEvent? Parse(Dictionary<string, object>? fields, string machine, DateTime now)
    {
        if (fields is not { Count: 9 } || !machine.Equals(fields.GetValueOrDefault("machine")) ||
            fields.GetValueOrDefault("usb") is not string usb || usb is not ("A" or "B") ||
            fields.GetValueOrDefault("session") is not int session || session <= 0 ||
            fields.GetValueOrDefault("eventId") is not int id || id <= 0 ||
            fields.GetValueOrDefault("occurredUtc") is not string timestamp ||
            !DateTime.TryParseExact(timestamp, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc) || utc > now ||
            fields.GetValueOrDefault("kind") is not string kind || kind is not ("attach" or "detach") ||
            fields.GetValueOrDefault("decision") is not string decision ||
            (kind == "attach" ? decision is not ("allow" or "deny") : decision != "none") ||
            fields.GetValueOrDefault("audit") is not string audit || audit is not ("ok" or "failed") ||
            fields.GetValueOrDefault("policyVersion") is not int version || version is not (1 or 2))
            return null;

        return new UsbEvent(machine, usb, session, id, utc, kind, decision, audit, version);
    }
}
