using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace UsbGuard.Core;

public sealed class UsbMonitor : IUsbDeviceSource
{
    ManagementEventWatcher? volumeWatcher;
    ManagementEventWatcher? deviceWatcher;
    int monitoring;

    public event Action<string?>? VolumeChanged;
    public event Action? DevicesChanged;
    public bool CanObserveVolumeChanges => Volatile.Read(ref monitoring) == 2;

    public void Start()
    {
        Volatile.Write(ref monitoring, 1);
        try
        {
            volumeWatcher = new ManagementEventWatcher(new WqlEventQuery(
                "SELECT * FROM Win32_VolumeChangeEvent WHERE EventType = 2 OR EventType = 3"));
            volumeWatcher.EventArrived += (_, e) => VolumeChanged?.Invoke(e.NewEvent["DriveName"] as string);
            volumeWatcher.Stopped += MonitoringStopped;
            volumeWatcher.Start();

            deviceWatcher = new ManagementEventWatcher(new WqlEventQuery(
                "SELECT * FROM Win32_DeviceChangeEvent WHERE EventType = 1 OR EventType = 2 OR EventType = 3"));
            deviceWatcher.EventArrived += (_, _) => DevicesChanged?.Invoke();
            deviceWatcher.Stopped += MonitoringStopped;
            deviceWatcher.Start();
            Interlocked.CompareExchange(ref monitoring, 2, 1);
        }
        catch
        {
            Volatile.Write(ref monitoring, 0);
            throw;
        }
    }

    void MonitoringStopped(object sender, StoppedEventArgs args)
    {
        if (Interlocked.Exchange(ref monitoring, 0) != 0) VolumeChanged?.Invoke(null);
    }

    public UsbDeviceInventory Enumerate()
    {
        var drives = new List<UsbDriveInfo>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
            if (GetDriveInfo(drive.Name) is { } info) drives.Add(info);
        }

        var mountNodes = drives.SelectMany(drive => drive.PnpAncestors)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nodes = new List<StoragePnpNode>();
        using var search = new ManagementObjectSearcher(
            "SELECT PNPDeviceID, Name, ConfigManagerErrorCode, CompatibleID FROM Win32_PnPEntity WHERE Present = TRUE");
        using var rows = search.Get();
        foreach (ManagementObject item in rows)
        using (item)
        {
            if (item["PNPDeviceID"] is not string id || mountNodes.Contains(id)) continue;

            bool usbStorage = id.StartsWith(@"USBSTOR\", StringComparison.OrdinalIgnoreCase);
            bool usbScsi = id.StartsWith(@"SCSI\Disk", StringComparison.OrdinalIgnoreCase) &&
                UsbDeviceIdentity.FromDiskInstance(id).Vendor is not null;
            // A blocked installation can leave only a USB mass-storage interface with no disk child.
            bool storageInterface = id.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase) &&
                item["CompatibleID"] is string[] ids &&
                ids.Any(value => value.StartsWith(@"USB\Class_08", StringComparison.OrdinalIgnoreCase));
            if (!usbStorage && !usbScsi && !storageInterface) continue;

            nodes.Add(new(id, item["Name"] as string ?? "Thiết bị lưu trữ USB",
                item["ConfigManagerErrorCode"] as uint?));
        }

        return new(drives, nodes);
    }

    public UsbDriveInfo? GetDriveInfo(string root)
    {
        string letter = root.TrimEnd('\\');
        if (letter.Length != 2 || !char.IsAsciiLetter(letter[0]) || letter[1] != ':') return null;
        root = letter + "\\";
        string? volumeId = GetVolumeId(root);

        using var parts = new ManagementObjectSearcher(
            $"ASSOCIATORS OF {{Win32_LogicalDisk.DeviceID='{letter}'}} WHERE AssocClass = Win32_LogicalDiskToPartition");
        using var partRows = parts.Get();
        foreach (ManagementObject part in partRows)
        using (part)
        {
            using var disks = new ManagementObjectSearcher(
                $"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{part["DeviceID"]}'}} WHERE AssocClass = Win32_DiskDriveToDiskPartition");
            using var diskRows = disks.Get();
            foreach (ManagementObject disk in diskRows)
            using (disk)
            {
                string pnpInstance = disk["PNPDeviceID"] as string ?? "";
                var identity = string.IsNullOrWhiteSpace(pnpInstance)
                    ? default
                    : UsbDeviceIdentity.FromDiskInstance(pnpInstance);
                if (identity.Vendor is null &&
                    !string.Equals(disk["InterfaceType"] as string, "USB", StringComparison.OrdinalIgnoreCase))
                    continue;

                // Verify root access without listing files, and check the mount did not change during discovery.
                bool readable = pnpInstance.Length > 0 && volumeId is not null && CanOpenRoot(root) &&
                    string.Equals(volumeId, GetVolumeId(root), StringComparison.OrdinalIgnoreCase);
                string label = "";
                long? capacity = null;
                if (readable)
                {
                    try
                    {
                        var drive = new DriveInfo(root);
                        label = drive.VolumeLabel;
                        capacity = drive.TotalSize;
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }

                return new UsbDriveInfo((disk["Model"] as string)?.Trim() ?? "USB", label,
                    new DeviceSnapshot(Guid.Empty, pnpInstance, identity.Vendor, identity.Product, identity.Serial,
                        root, readable, volumeId), identity.Ancestors ?? [pnpInstance], capacity);
            }
        }

        return null;
    }

    string? IUsbDeviceSource.GetVolumeId(string root) => GetVolumeId(root);

    internal static string? GetVolumeId(string root)
    {
        var name = new StringBuilder(64);
        return GetVolumeNameForVolumeMountPointW(root, name, (uint)name.Capacity) ? name.ToString() : null;
    }

    static bool CanOpenRoot(string root)
    {
        const uint listDirectory = 0x1;
        const uint shareReadWriteDelete = 0x7;
        const uint openExisting = 3;
        const uint backupSemantics = 0x02000000; // Required to open a directory handle.
        using var handle = CreateFileW(root, listDirectory, shareReadWriteDelete, IntPtr.Zero,
            openExisting, backupSemantics, IntPtr.Zero);
        return !handle.IsInvalid;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetVolumeNameForVolumeMountPointW(string root, StringBuilder name, uint nameLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern SafeFileHandle CreateFileW(string path, uint desiredAccess, uint shareMode, IntPtr securityAttributes,
        uint creationDisposition, uint flags, IntPtr templateFile);

    public void Dispose()
    {
        Volatile.Write(ref monitoring, 0);
        if (volumeWatcher is not null) volumeWatcher.Stopped -= MonitoringStopped;
        if (deviceWatcher is not null) deviceWatcher.Stopped -= MonitoringStopped;
        try { volumeWatcher?.Dispose(); }
        finally { deviceWatcher?.Dispose(); }
    }
}
