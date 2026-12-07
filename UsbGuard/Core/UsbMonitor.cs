using System.Management;
using System.Text.RegularExpressions;

namespace UsbGuard.Core;

/// <summary>Lớp 1: theo dõi cắm/rút USB và phát hiện bàn phím lạ (BadUSB).</summary>
public class UsbMonitor : IDisposable
{
    ManagementEventWatcher? _vol, _pnp;

    public event Action<UsbDriveInfo>? DriveArrived;
    public event Action<string>? DriveRemoved;
    /// <summary>name, deviceId, "VID:PID"</summary>
    public event Action<string, string, string>? KeyboardDetected;

    public void Start()
    {
        _vol = new ManagementEventWatcher(new WqlEventQuery(
            "SELECT * FROM Win32_VolumeChangeEvent WHERE EventType = 2 OR EventType = 3"));
        _vol.EventArrived += async (s, e) =>
        {
            int type = Convert.ToInt32(e.NewEvent["EventType"]);
            string drive = (string)e.NewEvent["DriveName"];
            if (type == 3) { DriveRemoved?.Invoke(drive); return; }
            await Task.Delay(1500); // chờ WMI cập nhật quan hệ ổ đĩa
            var info = GetDriveInfo(drive);
            if (info != null) DriveArrived?.Invoke(info);
        };
        _vol.Start();

        _pnp = new ManagementEventWatcher(new WqlEventQuery(
            "SELECT * FROM __InstanceCreationEvent WITHIN 2 WHERE TargetInstance ISA 'Win32_PnPEntity'"));
        _pnp.EventArrived += (s, e) =>
        {
            var t = (ManagementBaseObject)e.NewEvent["TargetInstance"];
            string id = t["DeviceID"] as string ?? "";
            string cls = t["PNPClass"] as string ?? "";
            string name = t["Name"] as string ?? "";
            if (cls != "Keyboard" && !name.Contains("Keyboard", StringComparison.OrdinalIgnoreCase)) return;
            var m = Regex.Match(id, @"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase);
            if (!m.Success) return; // bàn phím PS/2 nội bộ không có VID/PID
            KeyboardDetected?.Invoke(name, id, $"{m.Groups[1].Value}:{m.Groups[2].Value}".ToUpperInvariant());
        };
        _pnp.Start();
    }

    /// <summary>Lấy thông tin ổ USB (null nếu không phải ổ qua cổng USB).</summary>
    public static UsbDriveInfo? GetDriveInfo(string letter)
    {
        letter = letter.TrimEnd('\\');
        try
        {
            using var parts = new ManagementObjectSearcher(
                $"ASSOCIATORS OF {{Win32_LogicalDisk.DeviceID='{letter}'}} WHERE AssocClass = Win32_LogicalDiskToPartition");
            foreach (ManagementObject part in parts.Get())
            {
                using var disks = new ManagementObjectSearcher(
                    $"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{part["DeviceID"]}'}} WHERE AssocClass = Win32_DiskDriveToDiskPartition");
                foreach (ManagementObject d in disks.Get())
                {
                    if (!string.Equals(d["InterfaceType"] as string, "USB", StringComparison.OrdinalIgnoreCase)) continue;
                    string label = "";
                    try { label = new DriveInfo(letter).VolumeLabel; } catch { }
                    return new UsbDriveInfo(letter + "\\",
                        (d["Model"] as string)?.Trim() ?? "USB",
                        (d["SerialNumber"] as string)?.Trim() ?? "",
                        label);
                }
            }
        }
        catch { }
        return null;
    }

    public static void DisableDevice(string deviceId)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("pnputil", $"/disable-device \"{deviceId}\"")
        { CreateNoWindow = true, UseShellExecute = false };
        System.Diagnostics.Process.Start(psi)?.WaitForExit(5000);
    }

    public void Dispose()
    {
        _vol?.Stop(); _vol?.Dispose();
        _pnp?.Stop(); _pnp?.Dispose();
    }
}
