using System.Net;
using System.Text.Json;
using static System.Net.HttpStatusCode;

internal static class Checks
{
    internal static async Task<int> Run()
    {
        using var api = new LabApi();
        using var client = new HttpClient(api, disposeHandler: false) { BaseAddress = new(LabApi.Origin) };
        var tempDirectories = new List<string>();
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

            stage = "queue keeps multiple pending reports across reopen and drains in order";
            using var qApi = new LabApi();
            using var qClient = new HttpClient(qApi, disposeHandler: false) { BaseAddress = new(LabApi.Origin) };
            string qa = await Program.Enroll(qClient, "A", LabApi.TokenA);
            string qb = await Program.Enroll(qClient, "B", LabApi.TokenB);
            string queueDir = TempDirectory();
            DateTime qStart = qApi.UtcNow;
            await Expect(NoContent, HttpMethod.Post, LabApi.Heartbeat("A"), qa, Program.HeartbeatBody("applied", 1),
                qClient);
            await Expect(NoContent, HttpMethod.Post, LabApi.Heartbeat("B"), qb, Program.HeartbeatBody("applied", 1),
                qClient);
            var aAttach = new UsbEvent("A", "A", 11, 1, qStart, "attach", "allow", "ok", 1);
            var aDetach = new UsbEvent("A", "A", 11, 2, qStart, "detach", "none", "ok", 1);
            var bAttach = new UsbEvent("B", "B", 12, 2, qStart, "attach", "deny", "failed", 1);
            new AgentQueue(queueDir, "A").Enqueue(aAttach);
            new AgentQueue(queueDir, "A").Enqueue(aDetach);
            new AgentQueue(queueDir, "B").Enqueue(bAttach);
            var queueA = new AgentQueue(queueDir, "A");
            var queueB = new AgentQueue(queueDir, "B");
            Require(queueA.Pending().Length == 2 && queueA.Pending()[0] == aAttach && queueA.Pending()[1] == aDetach
                && queueB.Pending().Length == 1 && queueB.Pending()[0] == bAttach,
                "Reopened queues did not recover their own pending reports in order.");
            RequireThrows(() => queueB.Enqueue(aAttach), "A machine queue accepted another machine's report.");
            int bSends = 0;
            var bSender = Program.Sender(qClient, qb);
            var bDrained = await queueB.DrainAsync(report =>
            {
                bSends++;
                return bSender(report);
            });
            Require(bDrained == new DrainReport(1, 0, null) && bSends == 1 && queueA.Pending().Length == 2,
                "Draining one queue consumed another machine's reports.");
            int aSends = 0;
            var aSender = Program.Sender(qClient, qa);
            var aDrained = await queueA.DrainAsync(report =>
            {
                aSends++;
                return aSender(report);
            });
            Require(aDrained == new DrainReport(2, 0, null) && aSends == 2,
                "Queued reports were not acknowledged exactly once.");
            var emptyA = await queueA.DrainAsync(report =>
            {
                aSends++;
                return aSender(report);
            });
            Require(emptyA == new DrainReport(0, 0, null) && aSends == 2, "An empty drain resent a report.");
            string queueFleet = await Program.FleetSnapshot(qClient);
            AssertFleet(queueFleet, "A", "online", qStart, "applied", 1);
            AssertFleet(queueFleet, "B", "online", qStart, "applied", 1);
            using (var queueView = JsonDocument.Parse(queueFleet))
            {
                var aRow = queueView.RootElement[0];
                var bRow = queueView.RootElement[1];
                var aHistory = aRow.GetProperty("history");
                var bHistory = bRow.GetProperty("history");
                Require(aHistory.GetArrayLength() == 2
                        && aHistory[0].GetProperty("eventId").GetInt32() == 1
                        && aHistory[0].GetProperty("kind").GetString() == "attach"
                        && aHistory[1].GetProperty("eventId").GetInt32() == 2
                        && aHistory[1].GetProperty("kind").GetString() == "detach"
                        && aRow.GetProperty("connected").GetArrayLength() == 0,
                    "Queued A history is not ordered attach then detach.");
                Require(bHistory.GetArrayLength() == 1
                        && bHistory[0].GetProperty("eventId").GetInt32() == 2
                        && bRow.GetProperty("connected")[0].GetString() == "B",
                    "Queued B history was not kept separate.");
            }
            Pass();

            stage = "queue retains reports across lost ACK, rejection and conflict";
            using var rApi = new LabApi();
            using var rClient = new HttpClient(rApi, disposeHandler: false) { BaseAddress = new(LabApi.Origin) };
            string ra = await Program.Enroll(rClient, "A", LabApi.TokenA);
            string rb = await Program.Enroll(rClient, "B", LabApi.TokenB);
            string retryDir = TempDirectory();
            DateTime rStart = rApi.UtcNow;
            await Expect(NoContent, HttpMethod.Post, LabApi.Heartbeat("A"), ra, Program.HeartbeatBody("pending", 2),
                rClient);
            await Expect(NoContent, HttpMethod.Post, LabApi.Heartbeat("B"), rb, Program.HeartbeatBody("applied", 1),
                rClient);
            var retryQueue = new AgentQueue(retryDir, "A");
            var retryAttach = new UsbEvent("A", "A", 21, 1, rStart, "attach", "allow", "ok", 2);
            var retryDetach = new UsbEvent("A", "A", 21, 2, rStart, "detach", "none", "ok", 2);
            retryQueue.Enqueue(retryAttach);
            retryQueue.Enqueue(retryDetach);
            SendOutcome? lostProbe = null;
            var lostSender = Program.Sender(rClient, ra);
            var lostDrain = await retryQueue.DrainAsync(async report =>
            {
                SendOutcome actual = await lostSender(report);
                lostProbe = actual;
                return actual == SendOutcome.Acknowledged ? SendOutcome.Failed : actual;
            });
            Require(lostProbe == SendOutcome.Acknowledged && lostDrain == new DrainReport(0, 2, SendOutcome.Failed),
                "Lost acknowledgement did not retain every queued report.");
            string afterLost = await Program.FleetSnapshot(rClient);
            using (var lostView = JsonDocument.Parse(afterLost))
            {
                var lostRow = lostView.RootElement[0];
                Require(lostRow.GetProperty("history").GetArrayLength() == 1
                        && lostRow.GetProperty("connected")[0].GetString() == "A",
                    "Lost acknowledgement was not accepted by the API.");
            }
            var reopenedRetry = new AgentQueue(retryDir, "A");
            int retrySends = 0;
            var retrySender = Program.Sender(rClient, ra);
            var retried = await reopenedRetry.DrainAsync(report =>
            {
                retrySends++;
                return retrySender(report);
            });
            Require(retried == new DrainReport(2, 0, null) && retrySends == 2,
                "Reopened queue did not drain after the lost acknowledgement.");
            string afterRetry = await Program.FleetSnapshot(rClient);
            AssertFleet(afterRetry, "A", "online", rStart, "pending", 2);
            AssertFleet(afterRetry, "B", "online", rStart, "applied", 1);
            using (var retryView = JsonDocument.Parse(afterRetry))
            {
                var retryRow = retryView.RootElement[0];
                Require(retryRow.GetProperty("history").GetArrayLength() == 2
                        && retryRow.GetProperty("history")[0].GetProperty("eventId").GetInt32() == 1
                        && retryRow.GetProperty("history")[1].GetProperty("eventId").GetInt32() == 2
                        && retryRow.GetProperty("history")[0].GetProperty("session").GetInt32() == 21
                        && retryRow.GetProperty("history")[1].GetProperty("session").GetInt32() == 21
                        && retryRow.GetProperty("connected").GetArrayLength() == 0,
                    "Lost acknowledgement retry duplicated or reordered reports.");
            }
            var emptyRetry = await reopenedRetry.DrainAsync(report =>
            {
                retrySends++;
                return retrySender(report);
            });
            Require(emptyRetry == new DrainReport(0, 0, null) && retrySends == 2,
                "Empty drain resent an acknowledged report.");

            var rejectedEvent = new UsbEvent("A", "A", 22, 3, rStart, "attach", "allow", "ok", 1);
            reopenedRetry.Enqueue(rejectedEvent);
            var badCredential = await reopenedRetry.DrainAsync(Program.Sender(rClient, "Bearer wrong"));
            Require(badCredential == new DrainReport(0, 1, SendOutcome.Rejected),
                "Bad credential did not retain the queued report.");
            var afterBadCredential = new AgentQueue(retryDir, "A");
            Require(afterBadCredential.Pending().Length == 1 && afterBadCredential.Pending()[0] == rejectedEvent,
                "Rejected report was not preserved across reopen.");
            var foreignCredential = await afterBadCredential.DrainAsync(Program.Sender(rClient, rb));
            Require(foreignCredential == new DrainReport(0, 1, SendOutcome.Rejected),
                "Foreign credential did not retain the queued report.");

            var conflictEvent = new UsbEvent("A", "A", 23, 4, rStart, "attach", "allow", "ok", 1);
            afterBadCredential.Enqueue(conflictEvent);
            await Expect(NoContent, HttpMethod.Post, LabApi.Events("A"), ra,
                JsonSerializer.Serialize(conflictEvent with { Decision = "deny", Audit = "failed" }, Program.WebJson), rClient);
            var conflictDrain = await afterBadCredential.DrainAsync(Program.Sender(rClient, ra));
            Require(conflictDrain == new DrainReport(1, 1, SendOutcome.Rejected),
                "Conflict did not stop the drain and retain the conflicting report.");
            var conflictQueue = new AgentQueue(retryDir, "A");
            Require(conflictQueue.Pending().Length == 1 && conflictQueue.Pending()[0] == conflictEvent,
                "Conflicting report was not preserved across reopen.");
            var errorDrain = await conflictQueue.DrainAsync(
                _ => throw new HttpRequestException("simulated transport failure"));
            Require(errorDrain == new DrainReport(0, 1, SendOutcome.Failed),
                "Transport failure did not retain the conflicting report.");
            var afterError = new AgentQueue(retryDir, "A");
            Require(afterError.Pending().Length == 1 && afterError.Pending()[0] == conflictEvent,
                "Transport failure did not retain the conflicting report on disk.");
            await RequireThrowsAsync(() => conflictQueue.DrainAsync(
                    _ => throw new InvalidOperationException("unexpected drain failure")),
                "Unexpected drain failure was swallowed.");
            var afterUnexpected = new AgentQueue(retryDir, "A");
            Require(afterUnexpected.Pending().Length == 1 && afterUnexpected.Pending()[0] == conflictEvent,
                "Unexpected failure did not retain the conflicting report on disk.");

            var revokedEvent = new UsbEvent("B", "B", 24, 2, rStart, "attach", "deny", "failed", 1);
            var revokedQueue = new AgentQueue(retryDir, "B");
            revokedQueue.Enqueue(revokedEvent);
            string beforeRevoke = await Program.FleetSnapshot(rClient);
            rApi.Revoke("B");
            var revokedDrain = await revokedQueue.DrainAsync(Program.Sender(rClient, rb));
            Require(revokedDrain == new DrainReport(0, 1, SendOutcome.Rejected),
                "Revoked credential did not retain the queued report.");
            var revokedReopened = new AgentQueue(retryDir, "B");
            Require(revokedReopened.Pending().Length == 1 && revokedReopened.Pending()[0] == revokedEvent,
                "Revoked report was not preserved across reopen.");
            Require(beforeRevoke == await Program.FleetSnapshot(rClient),
                "A rejected queue drain changed fleet state.");
            Pass();

            stage = "invalid queue records fail closed without uploading";
            string corruptDir = TempDirectory();
            DateTime fixedTime = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var validRecord = new UsbEvent("A", "A", 31, 1, fixedTime, "attach", "allow", "ok", 1);
            var validQueue = new AgentQueue(corruptDir, "A");
            validQueue.Enqueue(validRecord);
            Require(validQueue.Enqueue(validRecord) == validRecord && validQueue.Pending().Length == 1,
                "Re-enqueueing an identical report changed the queue.");
            var conflictingRecord = new UsbEvent("A", "A", 31, 1, fixedTime, "detach", "none", "ok", 1);
            RequireThrows(() => validQueue.Enqueue(conflictingRecord),
                "A conflicting payload replaced an existing queue record.");
            string validPath = Path.Combine(corruptDir, "A-1.json");
            Require(File.ReadAllBytes(validPath).SequenceEqual(
                    JsonSerializer.SerializeToUtf8Bytes(validRecord, Program.WebJson)),
                "Published queue record is not the canonical payload.");
            File.WriteAllText(Path.Combine(corruptDir, "A-1.json.tmp"), "unfinished");
            Require(validQueue.Pending().Length == 1, "An unfinished temp file was treated as queued.");

            const string payload = """{"machine":"A","usb":"A","session":7,"eventId":2,"occurredUtc":"2030-01-01T00:00:00Z","kind":"attach","decision":"allow","audit":"ok","policyVersion":1}""";
            foreach (var (name, content) in new[]
            {
                ("A-2.json", "{"),
                ("A-2.json", payload[..^1] + ",\"path\":\"fake\"}"),
                ("A-2.json", payload.Replace("\"policyVersion\":1", "\"policyVersion\":1,\"policyVersion\":1")),
                ("A-3.json", payload),
                ("A-4.json", payload.Replace("\"machine\":\"A\"", "\"machine\":\"B\"")),
                ("A-0.json", payload.Replace("\"eventId\":2", "\"eventId\":0")),
                ("notes.txt", payload)
            })
            {
                string caseDir = TempDirectory();
                string casePath = Path.Combine(caseDir, name);
                File.WriteAllText(casePath, content);
                var badQueue = new AgentQueue(caseDir, "A");
                RequireThrows(() => badQueue.Pending(), $"Corrupt queue record {name} was accepted.");
                int uploads = 0;
                await RequireThrowsAsync(() => badQueue.DrainAsync(_ =>
                {
                    uploads++;
                    return Task.FromResult(SendOutcome.Acknowledged);
                }), $"Corrupt queue record {name} was uploaded.");
                Require(uploads == 0 && File.ReadAllText(casePath) == content,
                    $"Corrupt queue record {name} was modified or uploaded.");
            }

            string mixedDir = TempDirectory();
            new AgentQueue(mixedDir, "A").Enqueue(validRecord);
            File.WriteAllText(Path.Combine(mixedDir, "A-2.json"), "{");
            int mixedUploads = 0;
            await RequireThrowsAsync(() => new AgentQueue(mixedDir, "A").DrainAsync(_ =>
            {
                mixedUploads++;
                return Task.FromResult(SendOutcome.Acknowledged);
            }), "Drain uploaded while a corrupt record was present.");
            Require(mixedUploads == 0 && File.Exists(Path.Combine(mixedDir, "A-1.json"))
                    && File.Exists(Path.Combine(mixedDir, "A-2.json")),
                "Corrupt queue state was not preserved.");
            Pass();
            stage = "Q2 disk restart persists full state and fails closed";
            await RestartChecks.CheckDiskRestartAsync();
            Pass();

            stage = "Q2 lost ACK replay after restart is one 204 with identical state";
            await RestartChecks.CheckLostAckReplayAsync();
            Pass();

            stage = "Q2 conflict after restart retains its queue and leaves B independent";
            await RestartChecks.CheckConflictAndBAsync();
            Pass();

            stage = "Q2 old session detach cannot close a newer session after restart";
            await RestartChecks.CheckSessionAndHeartbeatAsync();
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
        finally
        {
            foreach (string path in tempDirectories)
            {
                try
                {
                    if (Directory.Exists(path))
                        Directory.Delete(path, recursive: true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        void Pass() => Console.WriteLine($"PASS {stage}");

        string TempDirectory()
        {
            string path = Path.Combine(Path.GetTempPath(), "central-lab-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            tempDirectories.Add(path);
            return path;
        }

        async Task Expect(HttpStatusCode expected, HttpMethod method, string path,
            string? authorization = null, string? json = null, HttpClient? on = null)
        {
            using var response = await Program.Send(on ?? client, method, path, authorization, json);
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

    internal static void Require(bool condition, string message)
    {
        if (!condition)
            throw new CheckFailure(message);
    }

    internal static void RequireThrows(Action action, string message)
    {
        try
        {
            action();
        }
        catch (InvalidOperationException)
        {
            return;
        }
        throw new CheckFailure(message);
    }

    private static async Task RequireThrowsAsync(Func<Task> action, string message)
    {
        try
        {
            await action();
        }
        catch (InvalidOperationException)
        {
            return;
        }
        throw new CheckFailure(message);
    }

    private sealed class CheckFailure(string message) : Exception(message) { }
}
