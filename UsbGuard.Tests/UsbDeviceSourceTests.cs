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

    [Fact]
    public void ReusedRootRevokesOnlyTheOldAttachmentAndPreservesTheOtherDrive()
    {
        var first = Drive(Root, "volume-A");
        var second = Drive(@"F:\", "volume-B");
        var replacement = Drive(Root, "volume-C");
        UsbDriveInfo[] connected = [first, second];
        var sessions = new AttachmentSessions();
        using var source = new FakeUsbDeviceSource
        {
            ReadInventory = () => new(connected, []),
            Lookup = root => connected.SingleOrDefault(drive => drive.Device.VolumeRoot == root)
        };
        source.VolumeChanged += sessions.RecordVolumeChange;
        source.Start();
        var initial = sessions.Refresh(source.Enumerate().Drives.Select(drive => drive.Device));
        var old = initial.Single(device => device.VolumeRoot == Root);
        var other = initial.Single(device => device.VolumeRoot == @"F:\");
        var oldRevision = sessions.VolumeRevision(Root);
        var otherRevision = sessions.VolumeRevision(@"F:\");
        Assert.True(sessions.AllowOnce(old.SessionId));
        Assert.True(sessions.AllowOnce(other.SessionId));

        connected = [replacement, second];
        source.RaiseVolumeChanged("e:");
        Assert.False(sessions.IsCurrentVolume(old, oldRevision, source));
        Assert.True(sessions.IsCurrentVolume(other, otherRevision, source));
        Assert.True(sessions.TryApplyVolumeChange(out _));

        var after = sessions.Refresh(source.Enumerate().Drives.Select(drive => drive.Device));
        Assert.NotEqual(old.SessionId, after.Single(device => device.VolumeRoot == Root).SessionId);
        Assert.Null(sessions.BeginImport(old.SessionId, remembered: false));
        Assert.Null(sessions.BeginImport(after.Single(device => device.VolumeRoot == Root).SessionId, remembered: false));
        Assert.Equal(other.SessionId, after.Single(device => device.VolumeRoot == @"F:\").SessionId);
        Assert.Equal(DecisionReason.AllowedOnce, sessions.BeginImport(other.SessionId, remembered: false));
    }

    [Fact]
    public void ChangeDuringMountLookupInvalidatesEvenWhenTheSameVolumeIsSeenAgain()
    {
        var drive = Drive(Root, "volume-A");
        var sessions = new AttachmentSessions();
        Action? changeDuringLookup = null;
        using var source = new FakeUsbDeviceSource
        {
            Lookup = _ =>
            {
                changeDuringLookup?.Invoke();
                return drive;
            }
        };
        source.VolumeChanged += sessions.RecordVolumeChange;
        source.Start();
        var old = Assert.Single(sessions.Refresh([drive.Device]));
        var revision = sessions.VolumeRevision(Root);
        Assert.True(sessions.AllowOnce(old.SessionId));
        Assert.True(sessions.IsCurrentVolume(old, revision, source));

        changeDuringLookup = () => source.RaiseVolumeChanged(null);

        Assert.False(sessions.IsCurrentVolume(old, revision, source));
        Assert.True(sessions.TryApplyVolumeChange(out var changedRoot));
        Assert.Null(changedRoot);
        var reattached = Assert.Single(sessions.Refresh([drive.Device]));
        Assert.NotEqual(old.SessionId, reattached.SessionId);
        Assert.Null(sessions.BeginImport(reattached.SessionId, remembered: false));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Root)]
    public async Task ObservationFailureRevokesOnlyTheAffectedScope(string? failedRoot)
    {
        var first = Drive(Root, "volume-A");
        var second = Drive(@"F:\", "volume-B");
        var sessions = new AttachmentSessions();
        var error = new IOException("Simulated USB observation failure");
        bool failing = false;
        using var source = new FakeUsbDeviceSource
        {
            ReadInventory = () => failing ? throw error : new([first, second], []),
            Lookup = root => failing && root == failedRoot ? throw error : root == Root ? first : second
        };
        source.Start();
        var attached = sessions.Refresh(source.Enumerate().Drives.Select(drive => drive.Device));
        var firstRevision = sessions.VolumeRevision(Root);
        var secondRevision = sessions.VolumeRevision(@"F:\");
        Assert.All(attached, device => Assert.True(sessions.AllowOnce(device.SessionId)));

        failing = true;
        var fault = await Assert.ThrowsAsync<IOException>(() => Task.Run(() =>
        {
            if (failedRoot is null)
                sessions.ReadObservation(source.Enumerate, root: null);
            else
                sessions.ReadObservation(() => source.GetDriveInfo(failedRoot), failedRoot);
        }));
        failing = false;

        Assert.Same(error, fault);
        Assert.False(sessions.IsCurrentVolume(attached[0], firstRevision, source));
        Assert.Equal(failedRoot is not null, sessions.IsCurrentVolume(attached[1], secondRevision, source));
        Assert.True(sessions.TryApplyVolumeChange(out var invalidated));
        Assert.Equal(failedRoot, invalidated);
        Assert.False(sessions.HasAllowance(attached[0].SessionId));
        Assert.Equal(failedRoot is not null, sessions.HasAllowance(attached[1].SessionId));
    }

    static UsbDriveInfo Drive(string root, string volumeId) =>
        new("Simulated USB", "", new(Guid.Empty, volumeId, "1234", "5678", volumeId, root, true, volumeId), [volumeId]);

    internal sealed class FakeUsbDeviceSource : IUsbDeviceSource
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
        public string? GetVolumeId(string root) => Lookup(root)?.Device.VolumeId;
        public void RaiseVolumeChanged(string? root) => VolumeChanged?.Invoke(root);
        public void RaiseDevicesChanged() => DevicesChanged?.Invoke();
        public void Dispose() => Disposed = true;
    }
}
