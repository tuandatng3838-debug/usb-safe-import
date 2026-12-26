using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public class WindowsImportSessionStorageTests
{
    const string Pnp = @"USBSTOR\DISK&VEN_PNY&PROD_USB_FLASH_DRIVE&REV_8.07\00000001&0";
    const string Volume = @"\\?\Volume{9c4a9b4c-7a90-45ac-ba87-210b724c442f}\";

    [Fact]
    public void SessionUsesApprovedInstanceAndNeverRevivesAfterReattachment()
    {
        var source = new Source();
        using var storage = new WindowsImportSessionStorage(source, Pnp);
        var mount = storage.Mount;
        Assert.True(storage.IsCurrent(mount));
        Assert.False(storage.IsCurrent(mount with { AttachmentId = Guid.NewGuid() }));
        source.Change(@"F:\");
        Assert.True(storage.IsCurrent(mount));
        source.Change(@"G:\");
        Assert.False(storage.IsCurrent(mount));
        Assert.Throws<OperationCanceledException>(() => storage.OpenRead(mount, "green-square.png"));
    }

    [Fact]
    public void StorageRefusesUnknownTargetsAndLostMonitoring()
    {
        Assert.Throws<InvalidOperationException>(() => new WindowsImportSessionStorage(new Source(), "different"));
        var source = new Source();
        using var storage = new WindowsImportSessionStorage(source, Pnp);
        source.CanObserveVolumeChanges = false;
        Assert.False(storage.IsCurrent(storage.Mount));
    }

    sealed class Source : IUsbDeviceSource
    {
        public event Action<string?>? VolumeChanged;
        public event Action? DevicesChanged;
        public bool CanObserveVolumeChanges { get; set; }
        public void Start() => CanObserveVolumeChanges = true;
        public void Change(string root) { VolumeChanged?.Invoke(root); DevicesChanged?.Invoke(); }
        public UsbDeviceInventory Enumerate() => new([GetDriveInfo(@"G:\")!], []);
        public UsbDriveInfo? GetDriveInfo(string root) => root == @"G:\"
            ? new("PNY", "PNY", new(Guid.Empty, Pnp, "154B", "6000", "00000001", root, true, Volume), [Pnp])
            : null;
        public string? GetVolumeId(string root) => root == @"G:\" ? Volume : null;
        public void Dispose() => CanObserveVolumeChanges = false;
    }
}
