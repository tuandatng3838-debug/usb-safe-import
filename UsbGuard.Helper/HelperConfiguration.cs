using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using UsbGuard.Core.Helper;

namespace UsbGuard.Helper;

internal sealed class HelperConfiguration
{
    public static string InstallDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "UsbGuard Helper");
    public static string DataDirectory => Path.Combine(InstallDirectory, "Data");
    public static string JournalPath => Path.Combine(DataDirectory, "journal.sqlite");
    public static string AuditPath => Path.Combine(DataDirectory, "audit.jsonl");

    public static (HelperBaseline Baseline, string[] Targets) Read()
    {
        string[] targets = JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(Path.Combine(DataDirectory, "baseline.json")))
            ?? throw new IOException("Missing baseline.");
        if (targets is not { Length: > 0 and <= 128 } || targets.Any(target => !StorageTarget.IsExactStorageInstance(target)) ||
            targets.Distinct(StringComparer.OrdinalIgnoreCase).Count() != targets.Length)
            throw new IOException("Invalid storage baseline.");
        targets = targets.Select(target => target.ToUpperInvariant()).Order(StringComparer.Ordinal).ToArray();
        string version = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(targets)));
        var plans = targets.Select(target => new HelperPolicyPlan(target, version,
            [new(WindowsDevicePolicyBackend.Setting, WindowsDevicePolicyBackend.Denied)]));
        return (new HelperBaseline(version, targets, [], plans), targets);
    }

    public static bool CheckPassword(string password)
    {
        string[] parts = File.ReadAllText(Path.Combine(DataDirectory, "password.verifier")).Trim().Split(':');
        if (parts is not [var saltText, var hashText]) return false;
        byte[] salt = Convert.FromBase64String(saltText);
        byte[] expected = Convert.FromBase64String(hashText);
        if (salt.Length != 16 || expected.Length != 32 || password.Length > 256) return false;
        byte[] actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, 600_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    public static void RequireLocalPolicyEnvironment()
    {
        using var search = new ManagementObjectSearcher("SELECT PartOfDomain FROM Win32_ComputerSystem");
        using var results = search.Get();
        var workgroup = results.Cast<ManagementObject>().ToArray();
        try
        {
            if (workgroup.Length != 1 || workgroup[0]["PartOfDomain"] is not false)
                throw new IOException("Backend chỉ hỗ trợ máy cục bộ trong workgroup.");
        }
        finally { foreach (var item in workgroup) item.Dispose(); }
        if (IsDeviceRegisteredWithManagement(out bool enrolled, 0, IntPtr.Zero) != 0 || enrolled)
            throw new IOException("Không xác minh được máy không có quản lý MDM.");
        int status = NetGetAadJoinInformation(null, out IntPtr join);
        try
        {
            // HRESULT S_FALSE is also success; lab workgroup systems return it with null join info.
            if (status < 0 || join != IntPtr.Zero)
                throw new IOException("Backend chỉ hỗ trợ máy không tham gia Entra ID.");
        }
        finally { if (join != IntPtr.Zero) NetFreeAadJoinInformation(join); }
    }

    [DllImport("mdmregistration.dll")]
    static extern int IsDeviceRegisteredWithManagement([MarshalAs(UnmanagedType.Bool)] out bool enrolled,
        uint length, IntPtr upn);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    static extern int NetGetAadJoinInformation(string? tenant, out IntPtr join);
    [DllImport("netapi32.dll")]
    static extern void NetFreeAadJoinInformation(IntPtr join);

    // Revalidate an actual disk at Apply time. Never authorize a disk hosting Windows
    // or a boot partition even if mistakenly included by the administrator.
    public static bool IsPresentStorageTarget(string target)
    {
        using var search = new ManagementObjectSearcher("SELECT * FROM Win32_DiskDrive");
        using var results = search.Get();
        foreach (ManagementObject disk in results)
        using (disk)
        {
            if (!string.Equals(disk["PNPDeviceID"] as string, target, StringComparison.OrdinalIgnoreCase)) continue;
            string? systemDrive = Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\');
            if (string.IsNullOrEmpty(systemDrive)) return false;
            using var partitions = disk.GetRelated("Win32_DiskPartition");
            foreach (ManagementObject partition in partitions)
            using (partition)
            {
                if (partition["BootPartition"] is true) return false;
                using var volumes = partition.GetRelated("Win32_LogicalDisk");
                foreach (ManagementObject volume in volumes)
                using (volume)
                    if (string.Equals(volume["DeviceID"] as string, systemDrive, StringComparison.OrdinalIgnoreCase))
                        return false;
            }
            return true;
        }
        return false;
    }

    public static uint? PnpProblem(string target)
    {
        using var search = new ManagementObjectSearcher("SELECT PNPDeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE Present = TRUE");
        using var results = search.Get();
        foreach (ManagementObject device in results)
        using (device)
            if (string.Equals(device["PNPDeviceID"] as string, target, StringComparison.OrdinalIgnoreCase))
                return device["ConfigManagerErrorCode"] as uint?;
        return null;
    }

    public static string ObservePnp(string target) => PnpProblem(target) is uint code
        ? $"PnP ConfigManagerErrorCode={code}" : "PnP: không tìm thấy instance đang gắn";
}
