using System.Net;

internal static class LocalAgent
{
    internal static async Task<int> Run(string machine, Uri origin, string queueDirectory)
    {
        if (machine is not ("A" or "B"))
            return 1;

        string other = machine == "A" ? "B" : "A";
        string token = machine == "A" ? LabApi.TokenA : LabApi.TokenB;
        string policyState = machine == "A" ? "applied" : "pending";
        int policyVersion = machine == "A" ? 1 : 2;
        int session = machine == "A" ? 7 : 8;
        string decision = machine == "A" ? "allow" : "deny";
        string audit = machine == "A" ? "ok" : "failed";

        using HttpClient client = LocalHost.Client(origin);
        string authorization = await Program.Enroll(client, machine, token);

        var queue = new AgentQueue(queueDirectory, machine);
        var send = Program.Sender(client, authorization);
        Func<UsbEvent, Task<SendOutcome>> sender = async report =>
        {
            try
            {
                return await send(report);
            }
            catch (TaskCanceledException)
            {
                return SendOutcome.Failed;
            }
        };

        // Immediate heartbeat.
        int heartbeatCode = await SendHeartbeat(client, machine, authorization, policyState, policyVersion);
        if (heartbeatCode != (int)HttpStatusCode.NoContent)
            return 1;

        // Synthetic attach event 1, enqueue then drain.
        var attach = new UsbEvent(machine, machine, session, 1, WholeUtcSecond(), "attach", decision, audit, policyVersion);
        queue.Enqueue(attach);
        DrainReport initial = await queue.DrainAsync(sender);
        if (initial.Remaining != 0)
            return 1;

        WriteLine("READY");

        UsbEvent? detach = null;
        Task<string?> readTask = Task.Run(Console.ReadLine);
        Task cadenceTask = Task.Delay(TimeSpan.FromSeconds(LabApi.CadenceSeconds));

        while (true)
        {
            Task finished = await Task.WhenAny(readTask, cadenceTask);

            if (finished == cadenceTask)
            {
                await SendHeartbeat(client, machine, authorization, policyState, policyVersion);
                await queue.DrainAsync(sender);
                cadenceTask = Task.Delay(TimeSpan.FromSeconds(LabApi.CadenceSeconds));
                continue;
            }

            string? line = await readTask;
            if (line is null)
                return 0;

            string command = line.Trim();
            if (command.Length == 0)
            {
                readTask = Task.Run(Console.ReadLine);
                continue;
            }

            if (command == "stop")
                return 0;

            if (command is "detach" or "flush")
            {
                // A second detach command replays the identical record after an ACK.
                if (command == "detach")
                {
                    detach ??= new UsbEvent(machine, machine, session, 2, WholeUtcSecond(),
                        "detach", "none", "ok", policyVersion);
                    queue.Enqueue(detach);
                }
                DrainReport report = await queue.DrainAsync(sender);
                WriteLine(report.Remaining.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            else if (command == "heartbeat")
            {
                int code = await SendHeartbeat(client, machine, authorization, policyState, policyVersion);
                WriteLine(code.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            else if (command == "cross")
            {
                int code = await SendHeartbeat(client, other, authorization, policyState, policyVersion);
                WriteLine(code.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            else if (command == "read")
            {
                int code = await ReadFleet(client, authorization);
                WriteLine(code.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            readTask = Task.Run(Console.ReadLine);
        }
    }

    private static DateTime WholeUtcSecond()
    {
        DateTime now = DateTime.UtcNow;
        return new(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, DateTimeKind.Utc);
    }

    private static void WriteLine(string value)
    {
        Console.Out.WriteLine(value);
        Console.Out.Flush();
    }

    private static async Task<int> SendHeartbeat(
        HttpClient client, string machine, string authorization, string policyState, int policyVersion)
    {
        try
        {
            using HttpResponseMessage response = await Program.Send(
                client, HttpMethod.Post, LabApi.Heartbeat(machine), authorization,
                Program.HeartbeatBody(policyState, policyVersion));
            return (int)response.StatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            return 0;
        }
    }

    private static async Task<int> ReadFleet(HttpClient client, string authorization)
    {
        try
        {
            using HttpResponseMessage response = await Program.Send(
                client, HttpMethod.Get, LabApi.Fleet, authorization);
            return (int)response.StatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            return 0;
        }
    }
}
