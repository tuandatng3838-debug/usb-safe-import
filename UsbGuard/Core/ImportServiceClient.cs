using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using UsbGuard.Core.Helper;

namespace UsbGuard.Core;

internal sealed class ImportServiceClient : IDisposable
{
    readonly NamedPipeClientStream pipe = new(".", ImportServiceProtocol.PipeName, PipeDirection.InOut,
        PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);

    public static bool IsRunning => ServiceProcessId() != 0;

    public async Task<ImportFile[]> ListAsync(CancellationToken cancel)
    {
        uint expected = ServiceProcessId();
        if (expected == 0) throw new IOException("Dịch vụ nhập USB chưa chạy.");
        await pipe.ConnectAsync(5000, cancel).ConfigureAwait(false);
        if (HelperIpc.ServerProcessId(pipe) != expected || ServiceProcessId() != expected)
            throw new UnauthorizedAccessException("Không xác minh được tiến trình dịch vụ nhập USB.");
        await ImportServiceProtocol.WriteAsync(pipe, "list", ImportServiceProtocol.MaximumRequest, cancel).ConfigureAwait(false);
        return await ImportServiceProtocol.ReadAsync<ImportFile[]>(pipe, ImportServiceProtocol.MaximumResponse, cancel).ConfigureAwait(false);
    }

    public async Task<ServiceImportResult> ImportAsync(Guid[] ids, CancellationToken cancel)
    {
        await ImportServiceProtocol.WriteAsync(pipe, ids, ImportServiceProtocol.MaximumRequest, cancel).ConfigureAwait(false);
        return await ImportServiceProtocol.ReadAsync<ServiceImportResult>(pipe, ImportServiceProtocol.MaximumResponse, cancel).ConfigureAwait(false);
    }

    public void Dispose() => pipe.Dispose();

    static uint ServiceProcessId()
    {
        IntPtr manager = OpenSCManagerW(null, null, 1);
        if (manager == IntPtr.Zero) return 0;
        try
        {
            IntPtr service = OpenServiceW(manager, ImportServiceProtocol.ServiceName, 4);
            if (service == IntPtr.Zero) return 0;
            try
            {
                return QueryServiceStatusEx(service, 0, out var status, Marshal.SizeOf<ServiceStatus>(), out _) && status.State == 4
                    ? status.ProcessId : 0;
            }
            finally { CloseServiceHandle(service); }
        }
        finally { CloseServiceHandle(manager); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ServiceStatus
    {
        public uint Type, State, Controls, Win32ExitCode, ServiceExitCode, CheckPoint, WaitHint, ProcessId, Flags;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern IntPtr OpenSCManagerW(string? machine, string? database, uint access);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern IntPtr OpenServiceW(IntPtr manager, string name, uint access);
    [DllImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool QueryServiceStatusEx(IntPtr service, int infoLevel, out ServiceStatus status, int size, out int bytesNeeded);
    [DllImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CloseServiceHandle(IntPtr handle);
}
