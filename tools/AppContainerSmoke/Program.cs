using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using UsbGuard.Core;

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(50));
await CheckRejectedInputs(deadline.Token);
foreach (var id in new[] { DemoFixtureId.GoldCircle, DemoFixtureId.GreenSquare, DemoFixtureId.RasterPdf, DemoFixtureId.PlainDocx, DemoFixtureId.ValuesXlsx, DemoFixtureId.TextPptx })
{
    var fixture = DemoFixtures.Get(id);
    byte[] source = await DemoFixtures.ReadAsync(fixture, deadline.Token);
    byte[] payload = await LabPngWorkerHost.RunAsync(fixture, source, deadline.Token);
    byte[] output = DemoFixtures.EncodeVerified(fixture, payload);
    Console.WriteLine($"{fixture.Name}: verified {payload.Length} bytes from Worker and SHA-256 {DemoFixtureManifest.Hash(output)}");
}

var listener = new TcpListener(IPAddress.Loopback, 0);
using var scope = new WorkerAppContainer(probe: true);
listener.Start();
try
{
    var endpoint = (IPEndPoint)listener.LocalEndpoint;
    await CheckHostProbe(scope, listener, endpoint.Port, deadline.Token);
    string report = await ObserveIsolatedProbe(scope, listener, (ushort)endpoint.Port, deadline.Token);
    await CheckHostProbe(scope, listener, endpoint.Port, deadline.Token);

    Console.WriteLine("AppContainer probe");
    Console.WriteLine(report);
    string[] results = report.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
    if (results.Length != 2 || results[0] != "File=DENIED")
        throw new InvalidDataException("The isolated Worker must return File=DENIED and one loopback result.");
    Console.WriteLine(results[1] switch
    {
        "Loopback=DENIED" => "Loopback access explicitly denied. The listener accepted no isolated connection.",
        "Loopback=TIMEOUT" => "No isolated loopback connection observed within the test deadline. The probe timed out.",
        _ => throw new InvalidDataException("Unexpected isolated loopback result.")
    });
}
finally { listener.Stop(); }

static async Task<string> ObserveIsolatedProbe(WorkerAppContainer scope, TcpListener listener, ushort port,
    CancellationToken token)
{
    using var observation = CancellationTokenSource.CreateLinkedTokenSource(token);
    var accept = listener.AcceptTcpClientAsync(observation.Token);
    try
    {
        return await LabPngWorkerHost.RunIsolationProbeAsync(scope, port, token);
    }
    finally
    {
        // Keep accepting through Worker exit and a short window for queued connections.
        observation.CancelAfter(TimeSpan.FromSeconds(1));
        try
        {
            using var connection = await accept;
            throw new InvalidDataException("The isolated Worker reached the loopback listener.");
        }
        catch (OperationCanceledException) when (observation.IsCancellationRequested && !token.IsCancellationRequested)
        {
            if (listener.Pending())
                throw new InvalidDataException("A connection arrived during the isolated Worker probe.");
        }
    }
}

static async Task CheckRejectedInputs(CancellationToken token)
{
    var fixture = DemoFixtures.Get(DemoFixtureId.GoldCircle);
    byte[] changed = await DemoFixtures.ReadAsync(fixture, token);
    changed[^1] ^= 1;
    await ExpectRejection(fixture, changed, token);

    var text = DemoFixtures.Get(DemoFixtureId.TextFake);
    await ExpectRejection(text, await DemoFixtures.ReadAsync(text, token), token);
    var pdf = DemoFixtures.Get(DemoFixtureId.RasterPdf);
    byte[] changedPdf = await DemoFixtures.ReadAsync(pdf, token);
    changedPdf[^1] ^= 1;
    await ExpectRejection(pdf, changedPdf, token);
    var docx = DemoFixtures.Get(DemoFixtureId.PlainDocx);
    byte[] changedDocx = await DemoFixtures.ReadAsync(docx, token);
    changedDocx[^1] ^= 1;
    await ExpectRejection(docx, changedDocx, token);
    var xlsx = DemoFixtures.Get(DemoFixtureId.ValuesXlsx);
    byte[] changedXlsx = await DemoFixtures.ReadAsync(xlsx, token);
    changedXlsx[^1] ^= 1;
    await ExpectRejection(xlsx, changedXlsx, token);
    var pptx = DemoFixtures.Get(DemoFixtureId.TextPptx);
    byte[] changedPptx = await DemoFixtures.ReadAsync(pptx, token);
    changedPptx[^1] ^= 1;
    await ExpectRejection(pptx, changedPptx, token);
    Console.WriteLine("Modified PNG, PDF, DOCX, XLSX and PPTX, and the text fixture were rejected.");
}

static async Task ExpectRejection(DemoFixture fixture, byte[] input, CancellationToken token)
{
    try { await LabPngWorkerHost.RunAsync(fixture, input, token); }
    catch (InvalidDataException) { return; }
    throw new InvalidOperationException($"Unexpected Worker result for {fixture.Name}.");
}

static async Task CheckHostProbe(WorkerAppContainer scope, TcpListener listener, int port, CancellationToken token)
{
    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
    deadline.CancelAfter(TimeSpan.FromSeconds(10));
    var config = new ProcessStartInfo(scope.ExecutablePath)
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        WorkingDirectory = Path.GetDirectoryName(scope.ExecutablePath)!,
        RedirectStandardOutput = true
    };
    config.ArgumentList.Add(LabPngWorkerHost.IsolationProbeArgument);
    config.ArgumentList.Add(port.ToString(CultureInfo.InvariantCulture));
    config.Environment.Clear();
    foreach (var entry in scope.WorkerEnvironment())
        config.Environment[entry.Key] = entry.Value;

    using var process = Process.Start(config) ?? throw new IOException("Cannot start the host Worker probe.");
    try
    {
        string report = await process.StandardOutput.ReadToEndAsync(deadline.Token);
        await process.WaitForExitAsync(deadline.Token);
        report = report.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n');
        if (process.ExitCode != 0 || report != "File=ALLOWED\nLoopback=ALLOWED")
            throw new InvalidDataException($"Host Worker probe exited with {process.ExitCode}. Output was {report}");
        using var accepted = await listener.AcceptTcpClientAsync(deadline.Token);
        Console.WriteLine("Host Worker probe read the sentinel and connected to the listener.");
    }
    finally
    {
        if (!process.HasExited)
            process.Kill();
    }
}
