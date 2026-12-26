using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using UsbGuard.Core.Helper;

namespace UsbGuard.Helper;

internal static class WindowsPrincipalContext
{
    public static HelperElevatedContext Read(NamedPipeClientStream pipe)
    {
        uint pid = HelperIpc.ServerProcessId(pipe);
        using var process = OpenProcess(0x1000, false, pid);
        if (process.IsInvalid || !OpenProcessToken(process, 0x0008, out var token))
            throw new IOException("Cannot authenticate the calling process.");
        using (token)
        using (var caller = new WindowsIdentity(token.DangerousGetHandle()))
        using (var current = WindowsIdentity.GetCurrent())
        {
            int session = Process.GetCurrentProcess().SessionId;
            if (!ProcessIdToSessionId(pid, out uint callerSession) || callerSession != session ||
                HelperIpc.ServerProcessId(pipe) != pid)
                throw new IOException("Caller session changed.");
            string? sessionSid = SessionSid(session);
            string callerSid = caller.User?.Value ?? "";
            string currentSid = current.User?.Value ?? "";
            // Both the pipe server identity and the actual interactive owner must
            // match the elevated account for Hello to be used as evidence.
            if (sessionSid != callerSid)
                throw new IOException("Caller does not own the interactive session.");
            return new(callerSid, currentSid, new WindowsPrincipal(current).IsInRole(WindowsBuiltInRole.Administrator),
                Guid.NewGuid());
        }
    }

    public static bool StillMatches(HelperElevatedContext context)
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator) &&
            identity.User?.Value == context.ElevatedSid &&
            SessionSid(Process.GetCurrentProcess().SessionId) == context.InitiatorSid;
    }

    static string? SessionSid(int session)
    {
        string? user = Query(session, 5);
        string? domain = Query(session, 7);
        if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(domain)) return null;
        try { return ((SecurityIdentifier)new NTAccount(domain, user).Translate(typeof(SecurityIdentifier))).Value; }
        catch (IdentityNotMappedException) { return null; }
    }

    static string? Query(int session, int information)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, session, information, out IntPtr buffer, out _)) return null;
        try { return Marshal.PtrToStringUni(buffer); }
        finally { WTSFreeMemory(buffer); }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool ProcessIdToSessionId(uint pid, out uint session);
    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool WTSQuerySessionInformation(IntPtr server, int session, int information, out IntPtr buffer, out int bytes);
    [DllImport("wtsapi32.dll")]
    static extern void WTSFreeMemory(IntPtr buffer);
}
