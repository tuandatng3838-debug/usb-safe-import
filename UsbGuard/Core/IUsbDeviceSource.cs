namespace UsbGuard.Core;

public interface IUsbDeviceSource : IDisposable
{
    // A null root signals a volume change whose root is unknown.
    // Both events may be raised on a background thread.
    event Action<string?>? VolumeChanged;
    event Action? DevicesChanged;
    bool CanObserveVolumeChanges { get; }

    // Subscribe before starting. Startup and query exceptions propagate to the caller.
    void Start();
    UsbDeviceInventory Enumerate();

    // Returns null when there is no matching USB drive at the requested root.
    UsbDriveInfo? GetDriveInfo(string root);

    // Fast mount check during a snapshot. Returns null when the root is unavailable.
    string? GetVolumeId(string root);
}

public record UsbDriveInfo(string Model, string Label, DeviceSnapshot Device, IReadOnlyList<string> PnpAncestors,
    long? Capacity = null);
public sealed record StoragePnpNode(string PnpInstanceId, string Name, uint? ConfigurationError);
public sealed record UsbDeviceInventory(IReadOnlyList<UsbDriveInfo> Drives, IReadOnlyList<StoragePnpNode> NodesWithoutVolume);
