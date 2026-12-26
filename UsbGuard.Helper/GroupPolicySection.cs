using System.Runtime.InteropServices;

namespace UsbGuard.Helper;

internal sealed class GroupPolicySection : IDisposable
{
    readonly IntPtr section;
    public GroupPolicySection()
    {
        section = EnterCriticalPolicySection(true);
        if (section == IntPtr.Zero) throw new IOException("Cannot pause Group Policy refresh.");
    }
    public void Dispose() => LeaveCriticalPolicySection(section);

    [DllImport("userenv.dll", SetLastError = true)]
    static extern IntPtr EnterCriticalPolicySection([MarshalAs(UnmanagedType.Bool)] bool machine);
    [DllImport("userenv.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool LeaveCriticalPolicySection(IntPtr section);
}
