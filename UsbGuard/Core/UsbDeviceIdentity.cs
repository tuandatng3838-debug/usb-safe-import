using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace UsbGuard.Core;

public static class UsbDeviceIdentity
{
    const int Success = 0;
    const int MaxDeviceIdLength = 200;
    const uint CapabilitiesProperty = 0x10; // CM_DRP_CAPABILITIES
    const uint UniqueIdCapability = 0x10;  // CM_DEVCAP_UNIQUEID
    const uint RegistryDword = 4;

    static readonly Regex UsbNode = new(
        @"^USB\\VID_([0-9A-F]{4})&PID_([0-9A-F]{4})\\([^\\]+)$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    // UASP may expose a SCSI disk. Use the physical USB parent's identity.
    public static (string? Vendor, string? Product, string? Serial, IReadOnlyList<string>? Ancestors) FromDiskInstance(string diskInstanceId)
    {
        if (CM_Locate_DevNodeW(out uint node, diskInstanceId, 0) != Success)
            return default;

        var ancestors = new List<string>();
        for (int depth = 0; depth < 32; depth++)
        {
            var idBuffer = new StringBuilder(MaxDeviceIdLength);
            if (CM_Get_Device_IDW(node, idBuffer, idBuffer.Capacity, 0) != Success)
                return default;

            string id = idBuffer.ToString();
            ancestors.Add(id);
            var match = UsbNode.Match(id);
            if (match.Success)
            {
                // With UniqueID=false, PnP may put a location-derived value here.
                string? serial = HasUniqueId(node) ? match.Groups[3].Value : null;
                return (match.Groups[1].Value, match.Groups[2].Value, serial, ancestors);
            }

            // A hub's VID/PID must never be mistaken for its attached storage device.
            if (id.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase) &&
                !id.Contains("&MI_", StringComparison.OrdinalIgnoreCase))
                return default;

            if (CM_Get_Parent(out uint parent, node, 0) != Success)
                return default;
            node = parent;
        }
        return default;
    }

    static bool HasUniqueId(uint node)
    {
        uint length = sizeof(uint);
        return CM_Get_DevNode_Registry_PropertyW(node, CapabilitiesProperty, out uint dataType,
            out uint capabilities, ref length, 0) == Success &&
            dataType == RegistryDword && length == sizeof(uint) &&
            (capabilities & UniqueIdCapability) != 0;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int CM_Locate_DevNodeW(out uint device, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int CM_Get_Device_IDW(uint device, StringBuilder buffer, int bufferLength, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    static extern int CM_Get_Parent(out uint parent, uint device, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    static extern int CM_Get_DevNode_Registry_PropertyW(uint device, uint property, out uint dataType,
        out uint value, ref uint length, uint flags);
}
