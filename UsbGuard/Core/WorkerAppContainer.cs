using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace UsbGuard.Core;

internal sealed class WorkerAppContainer : IDisposable
{
    internal const string SentinelName = "outside-sentinel.txt";
    internal const string SentinelText = "UsbGuard AppContainer isolation probe";
    const string WorkerName = "UsbGuard.Worker.exe";
    // Danh sách tệp Worker được chép vào thư mục tạm. Kiểm tra môi trường dùng cùng danh sách này.
    internal static readonly string[] RequiredFiles = { WorkerName, "UsbGuard.Worker.dll",
        "UsbGuard.Worker.deps.json", "UsbGuard.Worker.runtimeconfig.json",
        "Microsoft.Windows.SDK.NET.dll", "WinRT.Runtime.dll" };
    readonly string profile = "UsbGuard.Worker." + Guid.NewGuid().ToString("N");
    readonly IntPtr sid;
    readonly DirectoryInfo root;
    readonly DirectoryInfo code;
    readonly string profileLocalAppData;
    bool disposed;

    public WorkerAppContainer(bool probe)
    {
        int result = CreateAppContainerProfile(profile, "USB Guard Worker", "Fixed fixture worker",
            IntPtr.Zero, 0, out sid);
        if (result < 0) throw new IOException($"CreateAppContainerProfile failed (0x{result:X8}).");
        DirectoryInfo? prepared = null;
        try
        {
            var identity = new SecurityIdentifier(sid);
            profileLocalAppData = GetProfileLocalAppData(identity);
            prepared = Directory.CreateTempSubdirectory("UsbGuard-worker-");
            root = prepared;
            RestrictRoot(root);
            code = root.CreateSubdirectory("Code");
            Allow(root, identity, FileSystemRights.Traverse, InheritanceFlags.None);
            Allow(code, identity, FileSystemRights.ReadAndExecute, InheritanceFlags.ObjectInherit | InheritanceFlags.ContainerInherit);
            foreach (string name in RequiredFiles)
            {
                using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Worker", name));
                using var destination = new FileStream(Path.Combine(code.FullName, name), FileMode.CreateNew, FileAccess.Write);
                source.CopyTo(destination);
            }
            if (probe)
            {
                File.WriteAllText(SentinelPath, SentinelText);
                VerifyHostCanReadSentinel();
            }
        }
        catch
        {
            Cleanup(prepared);
            throw;
        }
    }

    string SentinelPath => Path.Combine(root.FullName, SentinelName);
    internal string ExecutablePath => Path.Combine(code.FullName, WorkerName);

    public void VerifyHostCanReadSentinel()
    {
        if (File.ReadAllText(SentinelPath) != SentinelText)
            throw new IOException("The host cannot verify the isolation sentinel.");
    }

    public SafeProcessHandle Start(string arguments, AnonymousPipeServerStream input, AnonymousPipeServerStream output,
        Action<SafeProcessHandle> attachToJob)
    {
        string executable = ExecutablePath;
        IntPtr size = IntPtr.Zero;
        if (InitializeProcThreadAttributeList(IntPtr.Zero, 2, 0, ref size) || Marshal.GetLastWin32Error() != 122)
            throw Error("Size AppContainer launch attributes");
        IntPtr attributes = Marshal.AllocHGlobal(size);
        IntPtr capabilities = IntPtr.Zero, inherited = IntPtr.Zero, environment = IntPtr.Zero;
        bool initialized = false;
        try
        {
            if (!InitializeProcThreadAttributeList(attributes, 2, 0, ref size))
                throw Error("Initialize AppContainer launch attributes");
            initialized = true;
            var security = new SecurityCapabilities { AppContainerSid = sid };
            capabilities = Marshal.AllocHGlobal(Marshal.SizeOf<SecurityCapabilities>());
            Marshal.StructureToPtr(security, capabilities, false);
            SetAttribute(attributes, 0x20009, capabilities, Marshal.SizeOf<SecurityCapabilities>()); // SECURITY_CAPABILITIES

            IntPtr childInput = input.ClientSafePipeHandle.DangerousGetHandle();
            IntPtr childOutput = output.ClientSafePipeHandle.DangerousGetHandle();
            inherited = Marshal.AllocHGlobal(2 * IntPtr.Size);
            Marshal.WriteIntPtr(inherited, 0, childInput);
            Marshal.WriteIntPtr(inherited, IntPtr.Size, childOutput);
            SetAttribute(attributes, 0x20002, inherited, 2 * IntPtr.Size); // HANDLE_LIST
            var startup = new StartupInfoEx
            {
                Info = new StartupInfo
                {
                    Size = Marshal.SizeOf<StartupInfoEx>(),
                    Flags = 0x100, // STARTF_USESTDHANDLES
                    Input = childInput, Output = childOutput, Error = childOutput
                },
                Attributes = attributes
            };

            // Supply only Windows paths and the profile's redirected storage.
            string entries = string.Join('\0', WorkerEnvironment().Select(entry => $"{entry.Key}={entry.Value}"));
            environment = Marshal.StringToHGlobalUni(entries + "\0");
            const uint flags = 0x00080000 | 0x08000000 | 0x00000004 | 0x00000400; // extended, hidden, suspended, Unicode
            var command = new StringBuilder($"\"{executable}\" {arguments}");
            if (!CreateProcessW(executable, command, IntPtr.Zero, IntPtr.Zero, true, flags,
                environment, code.FullName, ref startup, out var created))
            {
                int error = Marshal.GetLastWin32Error();
                if (error == 203)
                {
                    bool hasLocalAppData = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LOCALAPPDATA"));
                    throw new Win32Exception(error,
                        $"CreateProcessW failed with ERROR_ENVVAR_NOT_FOUND (203) after profile creation. " +
                        $"Broker LOCALAPPDATA is {(hasLocalAppData ? "set" : "missing")}.");
                }
                throw new Win32Exception(error, $"CreateProcessW failed for the suspended AppContainer Worker ({error}).");
            }

            var process = new SafeProcessHandle(created.Process, ownsHandle: true);
            using var thread = new SafeFileHandle(created.Thread, ownsHandle: true);
            try
            {
                input.DisposeLocalCopyOfClientHandle();
                output.DisposeLocalCopyOfClientHandle();
                VerifyToken(process);
                attachToJob(process);
                if (ResumeThread(thread) != 1) throw Error("Resume AppContainer Worker");
                return process;
            }
            catch
            {
                Stop(process);
                process.Dispose();
                throw;
            }
        }
        finally
        {
            if (initialized) DeleteProcThreadAttributeList(attributes);
            Marshal.FreeHGlobal(environment);
            Marshal.FreeHGlobal(inherited);
            Marshal.FreeHGlobal(capabilities);
            Marshal.FreeHGlobal(attributes);
        }
    }

    static void SetAttribute(IntPtr attributes, int key, IntPtr buffer, int length)
    {
        if (!UpdateProcThreadAttribute(attributes, 0, (IntPtr)key, buffer, (IntPtr)length, IntPtr.Zero, IntPtr.Zero))
            throw Error("Set AppContainer launch attribute");
    }

    void VerifyToken(SafeProcessHandle process)
    {
        if (!OpenProcessToken(process, 0x8, out var token)) throw Error("Open AppContainer Worker token");
        using (token)
        {
            bool appContainer = ReadToken(token, 29, data => Marshal.ReadInt32(data) != 0);
            bool sameSid = ReadToken(token, 31, data =>
            {
                IntPtr actual = Marshal.ReadIntPtr(data);
                return actual != IntPtr.Zero && EqualSid(sid, actual);
            });
            int capabilities = ReadToken(token, 30, data => Marshal.ReadInt32(data));
            if (!appContainer || !sameSid || capabilities != 0)
                throw new InvalidDataException("Unexpected AppContainer Worker token.");
        }
    }

    static T ReadToken<T>(SafeAccessTokenHandle token, int kind, Func<IntPtr, T> decode)
    {
        if (GetTokenInformation(token, kind, IntPtr.Zero, 0, out int size) || Marshal.GetLastWin32Error() != 122)
            throw Error("Size AppContainer token information");
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (!GetTokenInformation(token, kind, buffer, size, out _))
                throw Error("Read AppContainer token information");
            return decode(buffer);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public static uint WaitForExit(SafeProcessHandle process)
    {
        if (WaitForSingleObject(process, 15000) != 0) throw new IOException("AppContainer Worker did not exit.");
        if (!GetExitCodeProcess(process, out uint code)) throw Error("Read AppContainer Worker exit code");
        return code;
    }

    public static void Stop(SafeProcessHandle process)
    {
        if (WaitForSingleObject(process, 0) == 0) return;
        TerminateProcess(process, 1);
        WaitForSingleObject(process, 2000);
    }

    static void Allow(DirectoryInfo folder, SecurityIdentifier identity, FileSystemRights rights, InheritanceFlags inheritance)
    {
        var access = folder.GetAccessControl();
        access.AddAccessRule(new FileSystemAccessRule(identity, rights, inheritance, PropagationFlags.None, AccessControlType.Allow));
        folder.SetAccessControl(access);
    }

    static void RestrictRoot(DirectoryInfo folder)
    {
        using var current = WindowsIdentity.GetCurrent();
        var user = current.User ?? throw new IOException("The Worker staging owner is unavailable.");
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var access = new DirectorySecurity();
        access.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        const InheritanceFlags inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        foreach (var identity in new[] { user, system })
            access.AddAccessRule(new FileSystemAccessRule(identity, FileSystemRights.FullControl, inheritance,
                PropagationFlags.None, AccessControlType.Allow));
        folder.SetAccessControl(access);
    }

    static string GetProfileLocalAppData(SecurityIdentifier identity)
    {
        int result = GetAppContainerFolderPath(identity.Value, out IntPtr path);
        try
        {
            if (result < 0) throw new IOException($"GetAppContainerFolderPath failed (0x{result:X8}).");
            string? folder = Marshal.PtrToStringUni(path);
            if (folder is null || !Path.IsPathFullyQualified(folder))
                throw new IOException("GetAppContainerFolderPath did not return an absolute path.");
            return folder;
        }
        finally { Marshal.FreeCoTaskMem(path); }
    }

    internal IReadOnlyDictionary<string, string> WorkerEnvironment()
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string temp = Path.Combine(profileLocalAppData, "Temp");
        var entries = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["LOCALAPPDATA"] = profileLocalAppData,
            ["PATH"] = Environment.SystemDirectory,
            ["SystemRoot"] = windows,
            ["TEMP"] = temp,
            ["TMP"] = temp,
            ["WINDIR"] = windows
        };
        if (FindDotNetRoot() is { } dotnetRoot)
            entries["DOTNET_ROOT"] = dotnetRoot;
        return entries;
    }

    /// <summary>Thư mục chứa dotnet.exe mà Worker dùng. Null khi máy không có .NET dùng chung.</summary>
    internal static string? FindDotNetRoot()
    {
        string runtime = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        return File.Exists(Path.Combine(runtime, "dotnet.exe")) ? runtime : null;
    }

    void Cleanup(DirectoryInfo? path)
    {
        try { path?.Delete(recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        finally
        {
            int result = DeleteAppContainerProfile(profile);
            FreeSid(sid);
            if (result < 0)
                System.Diagnostics.Trace.TraceWarning("DeleteAppContainerProfile failed (0x{0:X8}).", result);
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Cleanup(root);
    }

    static Win32Exception Error(string operation) => new(Marshal.GetLastWin32Error(), operation);

    [StructLayout(LayoutKind.Sequential)]
    struct SecurityCapabilities
    {
        public IntPtr AppContainerSid, Capabilities;
        public uint CapabilityCount, Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct StartupInfo
    {
        public int Size;
        public IntPtr Reserved, Desktop, Title;
        public uint X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public ushort ShowWindow, ReservedSize;
        public IntPtr ReservedData, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct StartupInfoEx
    {
        public StartupInfo Info;
        public IntPtr Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo
    {
        public IntPtr Process, Thread;
        public uint ProcessId, ThreadId;
    }

    [DllImport("userenv.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int CreateAppContainerProfile(string name, string displayName, string description,
        IntPtr capabilities, uint capabilityCount, out IntPtr appContainerSid);

    [DllImport("userenv.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int DeleteAppContainerProfile(string name);

    [DllImport("userenv.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetAppContainerFolderPath(string appContainerSid, out IntPtr path);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    static extern IntPtr FreeSid(IntPtr sid);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    static extern bool EqualSid(IntPtr first, IntPtr second);

    [DllImport("advapi32.dll", SetLastError = true, ExactSpelling = true)]
    static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);

    [DllImport("advapi32.dll", SetLastError = true, ExactSpelling = true)]
    static extern bool GetTokenInformation(SafeAccessTokenHandle token, int kind, IntPtr buffer, int size, out int needed);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, uint flags, ref IntPtr size);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attribute, IntPtr value,
        IntPtr size, IntPtr previous, IntPtr returnedSize);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    static extern void DeleteProcThreadAttributeList(IntPtr list);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcessW(string application, StringBuilder command, IntPtr processAttributes,
        IntPtr threadAttributes, bool inheritHandles, uint creationFlags, IntPtr environment, string workingDirectory,
        ref StartupInfoEx startup, out ProcessInfo information);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    static extern uint ResumeThread(SafeFileHandle thread);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    static extern bool TerminateProcess(SafeProcessHandle process, uint code);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    static extern uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint code);
}
