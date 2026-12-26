namespace UsbGuard.Core;

// The service creates this storage from its administrator-approved PnP instance.
// A client never supplies a drive letter, volume GUID, or file path.
internal sealed class WindowsImportSessionStorage : IImportSessionStorage, IDisposable
{
    readonly IUsbDeviceSource source;
    readonly AttachmentSessions changes = new();
    readonly DeviceSnapshot device;
    readonly (long Unknown, long Root) revision;
    int disposed;

    public ImportMount Mount { get; }

    public WindowsImportSessionStorage(IUsbDeviceSource source, string approvedInstanceId)
    {
        this.source = source;
        source.VolumeChanged += changes.RecordVolumeChange;
        try
        {
            source.Start();
            long before = changes.Revision;
            var matches = source.Enumerate().Drives.Select(drive => drive.Device)
                .Where(candidate => candidate.VolumeReadable && candidate.VolumeRoot is not null && candidate.VolumeId is not null &&
                    string.Equals(candidate.PnpInstanceId, approvedInstanceId, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1) throw new InvalidOperationException("Approved USB must have exactly one readable volume.");
            device = matches[0];
            Mount = new(Guid.NewGuid(), device.VolumeId!);
            revision = changes.VolumeRevision(device.VolumeRoot!);
            if (before != changes.Revision || !IsCurrent(Mount))
                throw new OperationCanceledException("USB changed during discovery.");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public ImportServiceSession CreateSession(string authenticatedCaller, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        EnsureCurrent(Mount);
        var files = UsbRootFiles.List(Mount.VolumeId, cancel, maximumFiles: 128);
        EnsureCurrent(Mount);
        return new(authenticatedCaller, Mount, this, files.Select(file => file.Name));
    }

    public bool IsCurrent(ImportMount mount) => Volatile.Read(ref disposed) == 0 && mount == Mount &&
        changes.IsCurrentVolume(device, revision, source);

    public Stream OpenRead(ImportMount mount, string fileName)
    {
        EnsureCurrent(mount);
        var stream = UsbRootFiles.OpenVerifiedRead(mount.VolumeId, fileName, CancellationToken.None);
        if (IsCurrent(mount)) return stream;
        stream.Dispose();
        throw new OperationCanceledException("USB attachment changed.");
    }

    void EnsureCurrent(ImportMount mount)
    {
        if (!IsCurrent(mount)) throw new OperationCanceledException("USB attachment changed.");
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        source.VolumeChanged -= changes.RecordVolumeChange;
        source.Dispose();
    }
}
