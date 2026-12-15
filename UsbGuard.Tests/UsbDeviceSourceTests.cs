using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public class UsbDeviceSourceTests
{
    const string Root = @"E:\";

    [Fact]
    public async Task SourceReturnsInventoryAndLooksUpSelectedDrive()
    {
        var device = new DeviceSnapshot(Guid.Empty, @"USBSTOR\SIMULATED", "1234", "5678",
            "SIM123", Root, true, "simulated-volume");
        var drive = new UsbDriveInfo("Simulated USB", "Example", device, [device.PnpInstanceId]);
        var node = new StoragePnpNode(@"USBSTOR\UNMOUNTED", "Unmounted USB", 22);
        var inventory = new UsbDeviceInventory([drive], [node]);
        using IUsbDeviceSource source = new FakeUsbDeviceSource
        {
            ReadInventory = () => inventory,
            Lookup = root => root == Root ? drive : null
        };

        var observed = await Task.Run(source.Enumerate);
        Assert.Same(drive, Assert.Single(observed.Drives));
        Assert.Same(node, Assert.Single(observed.NodesWithoutVolume));
        Assert.Same(drive, await Task.Run(() => source.GetDriveInfo(Root)));
        Assert.Null(await Task.Run(() => source.GetDriveInfo(@"F:\")));
    }

    [Fact]
    public async Task SourcePropagatesStartupInventoryAndLookupFailures()
    {
        var startupError = new InvalidOperationException("Simulated watcher startup failure");
        var inventoryError = new UnauthorizedAccessException("Simulated inventory access denial");
        var lookupError = new UnauthorizedAccessException("Simulated lookup access denial");
        using IUsbDeviceSource source = new FakeUsbDeviceSource
        {
            StartMonitoring = () => throw startupError,
            ReadInventory = () => throw inventoryError,
            Lookup = _ => throw lookupError
        };

        Assert.Same(startupError, Assert.Throws<InvalidOperationException>(source.Start));
        Assert.False(source.CanObserveVolumeChanges);
        Assert.Same(inventoryError,
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Task.Run(source.Enumerate)));
        Assert.Same(lookupError,
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Task.Run(() => source.GetDriveInfo(Root))));
    }

    [Fact]
    public void SourceDeliversVolumeAndDeviceEventsToActiveSubscribers()
    {
        var fake = new FakeUsbDeviceSource();
        IUsbDeviceSource source = fake;
        var roots = new List<string?>();
        int deviceChanges = 0;
        Action<string?> onVolumeChanged = roots.Add;
        void OnDevicesChanged() => deviceChanges++;

        using (source)
        {
            source.VolumeChanged += onVolumeChanged;
            source.DevicesChanged += OnDevicesChanged;
            source.Start();
            Assert.True(fake.Started);
            Assert.True(source.CanObserveVolumeChanges);

            fake.RaiseVolumeChanged(Root);
            fake.RaiseVolumeChanged(null);
            fake.RaiseDevicesChanged();

            source.VolumeChanged -= onVolumeChanged;
            source.DevicesChanged -= OnDevicesChanged;
            fake.RaiseVolumeChanged(@"F:\");
            fake.RaiseDevicesChanged();
        }

        Assert.Collection(roots, root => Assert.Equal(Root, root), root => Assert.Null(root));
        Assert.Equal(1, deviceChanges);
        Assert.True(fake.Disposed);
        Assert.False(source.CanObserveVolumeChanges);
    }

    sealed class FakeUsbDeviceSource : IUsbDeviceSource
    {
        public event Action<string?>? VolumeChanged;
        public event Action? DevicesChanged;

        public Action StartMonitoring { get; init; } = () => { };
        public Func<UsbDeviceInventory> ReadInventory { get; init; } = () => new([], []);
        public Func<string, UsbDriveInfo?> Lookup { get; init; } = _ => null;
        public bool Started { get; private set; }
        public bool Disposed { get; private set; }
        public bool CanObserveVolumeChanges => Started && !Disposed;

        public void Start()
        {
            StartMonitoring();
            Started = true;
        }

        public UsbDeviceInventory Enumerate() => ReadInventory();
        public UsbDriveInfo? GetDriveInfo(string root) => Lookup(root);
        public void RaiseVolumeChanged(string? root) => VolumeChanged?.Invoke(root);
        public void RaiseDevicesChanged() => DevicesChanged?.Invoke();
        public void Dispose() => Disposed = true;
    }
}
