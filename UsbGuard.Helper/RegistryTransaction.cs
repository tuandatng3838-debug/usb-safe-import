using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace UsbGuard.Helper;

// Registry transactions supply atomic commit/conflict detection for registry writes.
// They do not include PnP state changes or SQLite commits.
[SupportedOSPlatform("windows")]
internal sealed class RegistryTransaction : IDisposable
{
    readonly SafeFileHandle transaction;

    public RegistryTransaction()
    {
        transaction = CreateTransaction(IntPtr.Zero, IntPtr.Zero, 0, 0, 0, 0, "UsbGuard policy");
        if (transaction.IsInvalid)
        {
            transaction.Dispose();
            throw new IOException("Cannot create registry transaction.", new Win32Exception(Marshal.GetLastWin32Error()));
        }
    }

    public RegistryKey? Open(RegistryKey root, string path, bool create = false, bool? expectedExisting = null)
    {
        uint disposition = 0;
        int result = create
            ? RegCreateKeyTransacted(root.Handle, path, 0, null, 0, 0x2001f, IntPtr.Zero,
                out var key, out disposition, transaction, IntPtr.Zero)
            : RegOpenKeyTransacted(root.Handle, path, 0, 0x2001f, out key, transaction, IntPtr.Zero);
        if (!create && result == 2) return null;
        if (result != 0) throw new IOException("Cannot open policy registry key.", new Win32Exception(result));
        if (expectedExisting.HasValue && (disposition == 2) != expectedExisting.Value)
        {
            key.Dispose();
            throw new IOException("Registry key presence changed before the policy write.");
        }
        return RegistryKey.FromHandle(key, RegistryView.Registry64);
    }

    public void Commit()
    {
        if (!CommitTransaction(transaction))
            throw new IOException("Registry transaction did not commit.", new Win32Exception(Marshal.GetLastWin32Error()));
    }

    public static long LastWrite(RegistryKey? key)
    {
        if (key is null) return 0;
        int result = RegQueryInfoKey(key.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
            IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out long lastWrite);
        if (result != 0) throw new IOException("Cannot query policy registry revision.", new Win32Exception(result));
        return lastWrite;
    }

    public void Dispose() => transaction.Dispose();

    [DllImport("KtmW32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateTransaction(IntPtr attributes, IntPtr unitOfWork, uint options,
        uint isolation, uint isolationFlags, uint timeout, string description);
    [DllImport("KtmW32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CommitTransaction(SafeFileHandle transaction);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern int RegOpenKeyTransacted(SafeRegistryHandle root, string path, uint options, int access,
        out SafeRegistryHandle result, SafeFileHandle transaction, IntPtr extended);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern int RegCreateKeyTransacted(SafeRegistryHandle root, string path, uint reserved,
        string? keyClass, uint options, int access, IntPtr security, out SafeRegistryHandle result,
        out uint disposition, SafeFileHandle transaction, IntPtr extended);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern int RegQueryInfoKey(SafeRegistryHandle key, IntPtr keyClass, IntPtr classLength,
        IntPtr reserved, IntPtr subkeys, IntPtr maximumSubkey, IntPtr maximumClass, IntPtr values,
        IntPtr maximumValueName, IntPtr maximumValueData, IntPtr descriptor, out long lastWrite);
}
