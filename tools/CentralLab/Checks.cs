using System.Net;
using System.Text.Json;
using static System.Net.HttpStatusCode;

internal static class Checks
{
    internal static async Task<int> Run()
    {
        using var api = new LabApi();
        using var client = new HttpClient(api, disposeHandler: false) { BaseAddress = new(LabApi.Origin) };
        string stage = "enrollment rejects any authorization and preserves both tokens";

        try
        {
            string initial = await Program.FleetSnapshot(client);
            string enrollA = Program.EnrollmentBody("A", LabApi.TokenA);
            string enrollB = Program.EnrollmentBody("B", LabApi.TokenB);
            foreach (string header in new[] { LabApi.Viewer, "Basic synthetic", "" })
                await Expect(Forbidden, HttpMethod.Post, LabApi.Enrollment, header, enrollA);
            await Expect(BadRequest, HttpMethod.Post, LabApi.Enrollment, json: """{"machine":"A"}""");
            await Expect(Unauthorized, HttpMethod.Post, LabApi.Enrollment,
                json: Program.EnrollmentBody("A", "wrong"));
            await Expect(Unauthorized, HttpMethod.Post, LabApi.Enrollment,
                json: Program.EnrollmentBody("B", LabApi.TokenA));

            foreach (string body in new[]
            {
                """{"machine":"A","token":"synthetic-enrollment-a","tok\uD800en":"x"}""",
                """{"machine":"A\uDC00","token":"synthetic-enrollment-a"}""",
                """{"machine":"A","token":"synthetic-enrollment-a","\u0074oken":"synthetic-enrollment-a"}"""
            })
                await Expect(BadRequest, HttpMethod.Post, LabApi.Enrollment, json: body);

            Require(initial == await Program.FleetSnapshot(client), "Denied enrollment changed fleet state.");
            string a = await Program.Enroll(client, "A", LabApi.TokenA);
            await Expect(Forbidden, HttpMethod.Post, LabApi.Enrollment, a, enrollB);
            string b = await Program.Enroll(client, "B", LabApi.TokenB);
            Require(a != b && a != LabApi.Viewer && b != LabApi.Viewer, "Credentials were not distinct.");
            await Expect(Unauthorized, HttpMethod.Post, LabApi.Enrollment, json: enrollA);
            await Expect(Unauthorized, HttpMethod.Post, LabApi.Enrollment, json: enrollB);
            Require(initial == await Program.FleetSnapshot(client), "Enrollment counted as a heartbeat.");
            Pass();

            stage = "viewer isolation, identity binding, and unsupported requests";
            string heartbeatA = LabApi.Heartbeat("A");
            string heartbeatB = LabApi.Heartbeat("B");
            string applied = Program.HeartbeatBody("applied", 1);
            await Expect(Unauthorized, HttpMethod.Get, LabApi.Fleet);
            await Expect(Unauthorized, HttpMethod.Get, LabApi.Fleet, "Bearer wrong");
            await Expect(Forbidden, HttpMethod.Get, LabApi.Fleet, a);
            await Expect(Forbidden, HttpMethod.Get, LabApi.Fleet, b);
            await Expect(Unauthorized, HttpMethod.Post, heartbeatA, json: applied);
            await Expect(Unauthorized, HttpMethod.Post, heartbeatA, "Bearer wrong", applied);
            await Expect(Forbidden, HttpMethod.Post, heartbeatA, LabApi.Viewer, applied);
            await Expect(Forbidden, HttpMethod.Post, heartbeatB, a, applied);
            await Expect(Forbidden, HttpMethod.Post, heartbeatA, b, applied);
            await Expect(NotFound, HttpMethod.Put, "/v1/policy", LabApi.Viewer, applied);
            await Expect(NotFound, HttpMethod.Put, "/v1/policy", a, applied);
            await Expect(NotFound, HttpMethod.Post, LabApi.Fleet, LabApi.Viewer, applied);
            await Expect(NotFound, HttpMethod.Get, "/v2/fleet", LabApi.Viewer);
            await Expect(NotFound, HttpMethod.Get, "http://other.invalid/v1/fleet", LabApi.Viewer);
            Require(initial == await Program.FleetSnapshot(client), "A denied request changed fleet state.");
            Pass();

            stage = "strict heartbeat JSON rejection leaves the last valid report intact";
            DateTime start = api.UtcNow;
            await Expect(NoContent, HttpMethod.Post, heartbeatA, a, applied);
            api.Advance(LabApi.CadenceSeconds);
            string beforeInvalid = await Program.FleetSnapshot(client);
            foreach (string body in new[]
            {
                "{",
                "[]",
                """{"policyState":"applied"}""",
                """{"policyState":"applied","policyVersion":1,"fileContent":"fake data"}""",
                """{"policyState":"applied","policyVersion":1,"unknown":0}""",
                """{"policyState":"applied","policyVersion":1,"policyVersion":2}""",
                """{"policyState":"applied","policyVersion":1,"\u0070olicyVersion":2}""",
                """{"policyState":"applied","policyVersion\uD800":1}""",
                """{"policyState":"applied\uD800","policyVersion":1}""",
                """{"policyState":"applied\uDC00","policyVersion":1}""",
                """{"policyState":"APPLIED","policyVersion":1}""",
                """{"policyState":null,"policyVersion":1}""",
                """{"policyState":"applied","policyVersion":"1"}""",
                """{"policyState":"applied","policyVersion":3}"""
            })
                await Expect(BadRequest, HttpMethod.Post, heartbeatA, a, body);
            await Expect(BadRequest, HttpMethod.Post, heartbeatA, a);
            Require(beforeInvalid == await Program.FleetSnapshot(client), "An invalid report changed fleet state.");
            Pass();

            stage = "UTC contact times, 30-second cadence, and exact offline boundary";
            AssertFleet(beforeInvalid, "A", "online", start, "applied", 1);
            AssertFleet(beforeInvalid, "B", "never-seen", null, null, null);
            DateTime bContact = api.UtcNow;
            string pending = Program.HeartbeatBody("pending", 2);
            await Expect(NoContent, HttpMethod.Post, heartbeatB, b, pending);
            api.Advance(LabApi.CadenceSeconds);
            DateTime aContact = api.UtcNow;
            await Expect(NoContent, HttpMethod.Post, heartbeatA, a, pending);
            api.Advance(2 * LabApi.CadenceSeconds - 1);
            string at89 = await Program.FleetSnapshot(client);
            AssertFleet(at89, "A", "online", aContact, "pending", 2);
            AssertFleet(at89, "B", "online", bContact, "pending", 2);
            api.Advance(1);
            string at90 = await Program.FleetSnapshot(client);
            AssertFleet(at90, "A", "online", aContact, "pending", 2);
            AssertFleet(at90, "B", "offline", bContact, "pending", 2);
            await Expect(NoContent, HttpMethod.Post, heartbeatB, b, applied);
            AssertFleet(await Program.FleetSnapshot(client), "B", "online", api.UtcNow, "applied", 1);
            Pass();

            stage = "USB event source and read permissions";
            const string eventsA = "/v1/machines/A/events";
            const string eventsB = "/v1/machines/B/events";
            const string attach = """{"machine":"A","usb":"A","session":7,"eventId":1,"occurredUtc":"2030-01-01T00:00:20Z","kind":"attach","decision":"allow","audit":"ok","policyVersion":1}""";
            const string detach = """{"machine":"A","usb":"A","session":7,"eventId":2,"occurredUtc":"2030-01-01T00:00:40Z","kind":"detach","decision":"none","audit":"ok","policyVersion":1}""";
            const string other = """{"machine":"B","usb":"B","session":7,"eventId":1,"occurredUtc":"2030-01-01T00:00:20Z","kind":"attach","decision":"deny","audit":"failed","policyVersion":1}""";
            string empty = await Program.FleetSnapshot(client);
            await Expect(Unauthorized, HttpMethod.Post, eventsA, json: attach);
            await Expect(Unauthorized, HttpMethod.Post, eventsA, "Bearer wrong", attach);
            await Expect(Forbidden, HttpMethod.Post, eventsA, LabApi.Viewer, attach);
            await Expect(Forbidden, HttpMethod.Post, eventsA, b, attach);
            await Expect(Forbidden, HttpMethod.Post, eventsB, a, other);
            await Expect(BadRequest, HttpMethod.Post, eventsA, a, attach.Replace("\"machine\":\"A\"", "\"machine\":\"B\""));
            await Expect(BadRequest, HttpMethod.Post, eventsA, a, other);
            await Expect(NotFound, HttpMethod.Get, eventsA, a);
            await Expect(NotFound, HttpMethod.Put, eventsA, LabApi.Viewer, attach);
            Require(empty == await Program.FleetSnapshot(client), "Forbidden write changed state.");
            Pass();

            stage = "invalid USB payloads leave history and contact untouched";
            foreach (string body in new[]
            {
                "{", "null", "[]", "{}", attach[..^1], attach[..^1] + ",\"path\":\"fake\"}",
                attach[..^1] + """, "\u0075sb":"A"}""", attach.Replace("attach", "execute"),
                attach.Replace("allow", "none"), detach.Replace("none", "allow"),
                attach.Replace("ok", "free text"), attach.Replace("allow", "report"),
                attach.Replace("20Z", "20"), attach.Replace("2030", "2031"),
                attach.Replace("20Z", "20+02:00"), attach.Replace("7,", "0,"),
                attach.Replace("eventId\":1", "eventId\":-1"), attach.Replace("Version\":1", "Version\":3"),
                attach.Replace("\"usb\":\"A\"", "\"usb\":\"C\""), attach.Replace("7,", "\"7\","),
                attach.Replace("ok", """\uD800"""), attach.Replace("\"session\":7,", "")
            })
                await Expect(BadRequest, HttpMethod.Post, eventsA, a, body);
            await Expect(BadRequest, HttpMethod.Post, eventsA, a);
            Require(empty == await Program.FleetSnapshot(client), "Invalid event changed state.");
            Pass();

            stage = "late events, scoped retries, conflicts and reconnect";
            api.Advance(LabApi.CadenceSeconds);
            await Expect(NoContent, HttpMethod.Post, eventsA, a, detach);
            await Expect(NoContent, HttpMethod.Post, eventsB, b, other);
            await Expect(NoContent, HttpMethod.Post, eventsA, a, attach);
            string history = await Program.FleetSnapshot(client);
            AssertFleet(history, "A", "offline", aContact, "pending", 2);
            AssertFleet(history, "B", "online", bContact.AddSeconds(LabApi.OfflineSeconds), "applied", 1);
            using (var snapshot = JsonDocument.Parse(history))
            {
                var first = snapshot.RootElement[0];
                var second = snapshot.RootElement[1];
                var events = first.GetProperty("history");
                Require(events.GetArrayLength() == 2 && events[0].GetProperty("kind").GetString() == "attach"
                    && events[1].GetProperty("kind").GetString() == "detach"
                    && first.GetProperty("connected").GetArrayLength() == 0, "Late attach restored a removed USB.");
                Require(second.GetProperty("history").GetArrayLength() == 1
                    && second.GetProperty("connected")[0].GetString() == "B", "Event IDs leaked between agents.");
            }
            await Expect(NoContent, HttpMethod.Post, eventsA, a, attach);
            await Expect(Conflict, HttpMethod.Post, eventsA, a, attach.Replace("allow", "deny"));
            Require(history == await Program.FleetSnapshot(client), "Retry or conflict changed state.");
            string dashboard = Program.Dashboard(history);
            Require(!dashboard.Contains(a) && !dashboard.Contains(b) && !dashboard.Contains("Bearer"),
                "Dashboard leaked credentials.");
            foreach (string expected in new[] { "A | offline", "B | online", "pending", aContact.ToString("u"),
                "USB B  phiên 7  attach  deny  audit=failed  v1", "#2  USB A  phiên 7  detach" })
                Require(dashboard.Contains(expected), $"Dashboard missing {expected}.");
            await Expect(NoContent, HttpMethod.Post, heartbeatA, a, applied);
            string reconnected = await Program.FleetSnapshot(client);
            AssertFleet(reconnected, "A", "online", api.UtcNow, "applied", 1);
            using (var before = JsonDocument.Parse(history))
            using (var after = JsonDocument.Parse(reconnected))
            {
                Require(before.RootElement[0].GetProperty("history").GetRawText()
                    == after.RootElement[0].GetProperty("history").GetRawText(), "Heartbeat changed history.");
                Require(before.RootElement[1].GetRawText() == after.RootElement[1].GetRawText(),
                    "Heartbeat from A changed B.");
            }
            var lines = Program.Dashboard(reconnected).Split(Environment.NewLine);
            Require(lines[0].EndsWith("USB ghi nhận —", StringComparison.Ordinal)
                && lines.Single(line => line.StartsWith("Máy B |", StringComparison.Ordinal))
                    .EndsWith("USB ghi nhận B", StringComparison.Ordinal), "Dashboard USB state after reconnect.");
            Pass();

            stage = "USB session isolation and same-second ordering";
            const string next = """{"machine":"A","usb":"A","session":8,"eventId":3,"occurredUtc":"2030-01-01T00:00:50Z","kind":"attach","decision":"allow","audit":"ok","policyVersion":1}""";
            const string stale = """{"machine":"A","usb":"A","session":7,"eventId":4,"occurredUtc":"2030-01-01T00:00:50Z","kind":"detach","decision":"none","audit":"ok","policyVersion":1}""";
            const string removed = """{"machine":"A","usb":"A","session":8,"eventId":5,"occurredUtc":"2030-01-01T00:00:50Z","kind":"detach","decision":"none","audit":"ok","policyVersion":1}""";
            await Expect(NoContent, HttpMethod.Post, eventsA, a, stale);
            await Expect(NoContent, HttpMethod.Post, eventsA, a, removed);
            // Deliver #3 after #5 at the same UTC second. Arrival order would leave A attached.
            await Expect(NoContent, HttpMethod.Post, eventsA, a, next);
            using (var snapshot = JsonDocument.Parse(await Program.FleetSnapshot(client)))
            {
                var row = snapshot.RootElement[0];
                Require(row.GetProperty("connected").GetArrayLength() == 0
                    && row.GetProperty("history")[2].GetProperty("eventId").GetInt32() == 3,
                    "Same-second late attach rolled back the matching detach.");
            }
            string newest = next.Replace("\"eventId\":3", "\"eventId\":6").Replace("\"session\":8", "\"session\":9");
            string previousSession = removed.Replace("\"eventId\":5", "\"eventId\":7");
            await Expect(NoContent, HttpMethod.Post, eventsA, a, newest);
            await Expect(NoContent, HttpMethod.Post, eventsA, a, previousSession);
            using (var snapshot = JsonDocument.Parse(await Program.FleetSnapshot(client)))
                Require(snapshot.RootElement[0].GetProperty("connected")[0].GetString() == "A",
                    "Old session 8 closed session 9.");
            Pass();

            stage = "local revocation denies heartbeats without resetting enrollment";
            string beforeRevocation = await Program.FleetSnapshot(client);
            api.Revoke("A");
            await Expect(Unauthorized, HttpMethod.Post, eventsA, a, attach);
            await Expect(Unauthorized, HttpMethod.Post, heartbeatA, a, applied);
            await Expect(Unauthorized, HttpMethod.Get, LabApi.Fleet, a);
            await Expect(Unauthorized, HttpMethod.Post, LabApi.Enrollment, json: enrollA);
            Require(beforeRevocation == await Program.FleetSnapshot(client), "Revocation or a denied request changed report history.");
            await Expect(NoContent, HttpMethod.Post, heartbeatB, b, pending);
            AssertFleet(await Program.FleetSnapshot(client), "B", "online", api.UtcNow, "pending", 2);
            Pass();
            return 0;
        }
        catch (CheckFailure ex)
        {
            Console.Error.WriteLine($"FAIL {stage}: {ex.Message}");
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"FAIL {stage}: unexpected {ex.GetType().Name}");
            return 1;
        }

        void Pass() => Console.WriteLine($"PASS {stage}");

        async Task Expect(HttpStatusCode expected, HttpMethod method, string path,
            string? authorization = null, string? json = null)
        {
            using var response = await Program.Send(client, method, path, authorization, json);
            Require(response.StatusCode == expected,
                $"{method} {path}: expected {(int)expected}, got {(int)response.StatusCode}.");
        }
    }

    private static void AssertFleet(string json, string machine, string status, DateTime? contact,
        string? state, int? version)
    {
        using var document = JsonDocument.Parse(json);
        var rows = document.RootElement;
        Require(rows.GetArrayLength() == 2, "Fleet must contain exactly two machines.");
        var row = rows.EnumerateArray().Single(r => r.GetProperty("machine").GetString() == machine);
        var time = row.GetProperty("lastContactUtc");
        var policyVersion = row.GetProperty("policyVersion");
        Require(row.GetProperty("status").GetString() == status, $"Wrong status for {machine}.");
        Require(contact is DateTime expected
                ? time.TryGetDateTime(out var actual) && actual.Kind == DateTimeKind.Utc && actual == expected
                : time.ValueKind == JsonValueKind.Null,
            $"Wrong UTC contact time for {machine}.");
        Require(row.GetProperty("policyState").GetString() == state, $"Wrong policy state for {machine}.");
        Require(version is int number ? policyVersion.GetInt32() == number : policyVersion.ValueKind == JsonValueKind.Null,
            $"Wrong policy version for {machine}.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new CheckFailure(message);
    }

    private sealed class CheckFailure(string message) : Exception(message) { }
}
