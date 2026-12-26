using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text.Json;
using UsbGuard.Core;

ServiceBase.Run(new ImportService());

internal sealed record ServiceConfiguration(string CallerSid, string ApprovedInstanceId);

internal sealed class ImportService : ServiceBase
{
    readonly CancellationTokenSource stop = new();
    Task? worker;

    public ImportService() => ServiceName = ImportServiceProtocol.ServiceName;

    protected override void OnStart(string[] args)
    {
        string data = Path.Combine(AppContext.BaseDirectory, "Data");
        var config = JsonSerializer.Deserialize<ServiceConfiguration>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "config.json")))
            ?? throw new InvalidDataException("Import service configuration is missing.");
        var caller = new SecurityIdentifier(config.CallerSid);
        if (!config.ApprovedInstanceId.StartsWith(@"USBSTOR\DISK", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("An exact approved USB storage instance is required.");
        using var current = WindowsIdentity.GetCurrent();
        if (current.User?.IsWellKnown(WellKnownSidType.LocalServiceSid) != true)
            throw new InvalidOperationException("Import service must run as LocalService.");
        worker = Task.Run(() => ServeAsync(config, caller, data, stop.Token));
    }

    protected override void OnStop()
    {
        stop.Cancel();
        try { worker?.Wait(TimeSpan.FromSeconds(20)); }
        catch (AggregateException error) when (error.InnerExceptions.All(e => e is OperationCanceledException)) { }
    }

    async Task ServeAsync(ServiceConfiguration config, SecurityIdentifier caller, string data, CancellationToken cancel)
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(caller, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));

        while (!cancel.IsCancellationRequested)
        {
            using var pipe = NamedPipeServerStreamAcl.Create(ImportServiceProtocol.PipeName, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 4096, 4096, security);
            await pipe.WaitForConnectionAsync(cancel).ConfigureAwait(false);
            try
            {
                using var first = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                first.CancelAfter(TimeSpan.FromSeconds(15));
                string command = await ImportServiceProtocol.ReadAsync<string>(pipe, ImportServiceProtocol.MaximumRequest, first.Token).ConfigureAwait(false);
                string? actualSid = null;
                pipe.RunAsClient(() =>
                {
                    using var identity = WindowsIdentity.GetCurrent(ifImpersonating: true);
                    actualSid = identity?.User?.Value;
                });
                if (command != "list" || actualSid != caller.Value) throw new UnauthorizedAccessException();

                using var storage = new WindowsImportSessionStorage(new UsbMonitor(), config.ApprovedInstanceId);
                var session = storage.CreateSession(actualSid, first.Token);
                await ImportServiceProtocol.WriteAsync(pipe, session.List(actualSid), ImportServiceProtocol.MaximumResponse, first.Token).ConfigureAwait(false);

                using var selection = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                selection.CancelAfter(TimeSpan.FromMinutes(5));
                Guid[] ids = await ImportServiceProtocol.ReadAsync<Guid[]>(pipe, ImportServiceProtocol.MaximumRequest, selection.Token).ConfigureAwait(false);
                using var runDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                runDeadline.CancelAfter(TimeSpan.FromMinutes(2));
                using var repository = new DemoRepository(data, Path.Combine(data, "history.sqlite"));
                var import = new DemoImport(repository, async (fixture, bytes, token) =>
                {
                    try { return await LabPngWorkerHost.RunAsync(fixture, bytes, token).ConfigureAwait(false); }
                    catch (Exception error) when (error is IOException or InvalidDataException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
                    {
                        File.AppendAllText(Path.Combine(data, "service-errors.log"), $"{DateTimeOffset.UtcNow:O} Worker: {error.GetType().Name}: {error.Message}\n");
                        throw;
                    }
                }, new FixtureScanEngine(), new DefenderScanEngine());
                var run = await session.ImportAsync(actualSid, ids, import, runDeadline.Token).ConfigureAwait(false);
                var response = repository.ExportApprovedServiceRun(run);
                await ImportServiceProtocol.WriteAsync(pipe, response, ImportServiceProtocol.MaximumResponse, runDeadline.Token).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException or InvalidOperationException or JsonException or ArgumentException)
            {
                // Drop the request and its session. Raw bytes never enter a pipe response.
                File.AppendAllText(Path.Combine(data, "service-errors.log"), $"{DateTimeOffset.UtcNow:O} {error.GetType().Name}\n");
            }
        }
    }
}
