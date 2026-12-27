using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

internal static class DevicePresence
{
    private const int CR_SUCCESS = 0;
    private const int CR_NO_SUCH_DEVNODE = 0x0000000D;

    private static readonly Regex InstanceIdPattern = new(
        @"\AUSB\\VID_[0-9A-F]{4}&PID_[0-9A-F]{4}\\[0-9A-Z]{1,80}\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    internal static bool IsPresent(string instanceId)
    {
        Validate(instanceId);

        int result = CM_Locate_DevNodeW(out _, instanceId, 0);
        return result switch
        {
            CR_SUCCESS => true,
            CR_NO_SUCH_DEVNODE => false,
            _ => throw new InvalidOperationException($"CM_Locate_DevNodeW failed with CONFIGRET 0x{result:X8}."),
        };
    }

    internal static void Validate(string instanceId)
    {
        if (instanceId is null || !InstanceIdPattern.IsMatch(instanceId))
        {
            throw new ArgumentException("Invalid device instance ID.", nameof(instanceId));
        }
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);
}
