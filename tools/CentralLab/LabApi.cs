using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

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

    private static readonly DateTime InitialUtcNow = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly Machine[] machines;
    private LabStore? store;

    internal DateTime UtcNow { get; private set; }

    internal LabApi() : this(InitialUtcNow, null) { }

    internal LabApi(string databasePath, DateTime utcNow)
        : this(databasePath, utcNow, createDatabase: false) { }

    internal LabApi(string databasePath, DateTime utcNow, bool createDatabase)
        : this(ValidateClock(utcNow),
            createDatabase ? LabStore.Create(databasePath) : LabStore.Open(databasePath)) { }

    private LabApi(DateTime utcNow, LabStore? store)
    {
        UtcNow = utcNow;
        this.store = store;
        if (store is null)
        {
            machines = [new("A", TokenA), new("B", TokenB)];
            return;
        }

        try
        {
            var loaded = store.ReadMachines().Select(state => new Machine(state)).ToArray();
            foreach (var report in store.ReadEvents())
                loaded.Single(machine => machine.Id == report.Machine).Events.Add(report.EventId, report);
            machines = loaded;
        }
        catch
        {
            store.Dispose();
            throw;
        }
    }

    internal static string Heartbeat(string machine) => $"/v1/machines/{machine}/heartbeat";
    internal static string Events(string machine) => $"/v1/machines/{machine}/events";
    internal void Advance(int seconds) => UtcNow = UtcNow.AddSeconds(seconds);
    internal void SetTime(DateTime utc) => UtcNow = ValidateClock(utc);

    internal void Revoke(string machine)
    {
        var target = machines.Single(m => m.Id == machine);
        if (store is not null && target.EnrollmentConsumed)
            store.Revoke(target.Id);
        target.Revoke();
    }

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
            byte[] digest = DigestCredential(credential);
            if (store is not null)
            {
                try
                {
                    store.ConsumeEnrollment(machine.Id, digest);
                }
                catch (Exception ex) when (IsStorageFailure(ex))
                {
                    return Status(HttpStatusCode.ServiceUnavailable);
                }
            }
            machine.Consume(digest);

            return Json(new { credential });
        }

        string? authorization = ReadAuthorization(request);
        var agent = authorization is null ? null : machines.FirstOrDefault(m => m.IsAuthorized(authorization));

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

                if (store is not null)
                {
                    EventWriteResult outcome;
                    try
                    {
                        outcome = store.StoreEvent(report);
                    }
                    catch (Exception ex) when (IsStorageFailure(ex))
                    {
                        return Status(HttpStatusCode.ServiceUnavailable);
                    }
                    if (outcome == EventWriteResult.Conflict)
                        return Status(HttpStatusCode.Conflict);
                    if (outcome == EventWriteResult.Retry)
                    {
                        target.Events.TryAdd(report.EventId, report);
                        return Status(HttpStatusCode.NoContent);
                    }
                    target.Events.Add(report.EventId, report);
                    return Status(HttpStatusCode.NoContent);
                }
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

            if (store is not null)
            {
                try
                {
                    store.RecordHeartbeat(target.Id, UtcNow, state, version);
                }
                catch (Exception ex) when (IsStorageFailure(ex))
                {
                    return Status(HttpStatusCode.ServiceUnavailable);
                }
            }
            target.RecordHeartbeat(UtcNow, state, version);
            return Status(HttpStatusCode.NoContent);
        }
        return Status(HttpStatusCode.NotFound);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            store?.Dispose();
            store = null;
        }
        base.Dispose(disposing);
    }

    private static DateTime ValidateClock(DateTime utcNow) => utcNow.Kind == DateTimeKind.Utc
        ? utcNow
        : throw new ArgumentException("Clock must be UTC.", nameof(utcNow));

    private static bool IsStorageFailure(Exception exception) =>
        exception is SqliteException or IOException or UnauthorizedAccessException;

    private static byte[] DigestCredential(string credential) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(credential));

    private static string TokenFor(string machine) => machine switch
    {
        "A" => TokenA,
        "B" => TokenB,
        _ => throw new ArgumentException("Unknown machine.", nameof(machine))
    };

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

    private sealed class Machine
    {
        internal Machine(string id, string token)
        {
            Id = id;
            Token = token;
        }

        internal Machine(StoredMachine state)
        {
            Id = state.Machine;
            EnrollmentConsumed = state.EnrollmentConsumed;
            Revoked = state.Revoked;
            CredentialDigest = state.CredentialDigest;
            LastContactUtc = state.LastContactUtc;
            PolicyState = state.PolicyState;
            PolicyVersion = state.PolicyVersion;
            Token = state.EnrollmentConsumed ? null : TokenFor(state.Machine);
        }

        internal string Id { get; }
        internal bool EnrollmentConsumed { get; private set; }
        internal bool Revoked { get; private set; }
        internal string? Token { get; private set; }
        internal byte[]? CredentialDigest { get; private set; }
        internal DateTime? LastContactUtc { get; private set; }
        internal string? PolicyState { get; private set; }
        internal int? PolicyVersion { get; private set; }
        internal Dictionary<int, UsbEvent> Events { get; } = new();

        internal void Consume(byte[] digest)
        {
            Token = null;
            EnrollmentConsumed = true;
            Revoked = false;
            CredentialDigest = digest;
        }

        internal void Revoke()
        {
            if (!EnrollmentConsumed)
                return;
            Revoked = true;
            CredentialDigest = null;
        }

        internal void RecordHeartbeat(DateTime utcNow, string state, int version)
        {
            PolicyState = state;
            PolicyVersion = version;
            LastContactUtc = utcNow;
        }

        internal bool IsAuthorized(string authorization)
        {
            if (CredentialDigest is not { } expected)
                return false;
            const string scheme = "Bearer ";
            if (!authorization.StartsWith(scheme, StringComparison.Ordinal) ||
                authorization.Length == scheme.Length)
                return false;
            byte[] actual = DigestCredential(authorization[scheme.Length..]);
            return CryptographicOperations.FixedTimeEquals(expected, actual);
        }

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
