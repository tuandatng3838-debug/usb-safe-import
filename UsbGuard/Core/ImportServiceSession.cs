namespace UsbGuard.Core;

internal sealed record ImportMount(Guid AttachmentId, string VolumeId);
internal sealed record ImportFile(Guid Id, string Name);
internal sealed record ImportSnapshot(byte[] Bytes, string Sha256);

// The host provides this storage under the service identity. The caller cannot
// select a storage identity, mount, or path when requesting a snapshot.
internal interface IImportSessionStorage
{
    bool IsCurrent(ImportMount mount);
    Stream OpenRead(ImportMount mount, string fileName);
}

internal sealed class ImportServiceSession
{
    readonly string owner;
    readonly ImportMount mount;
    readonly IImportSessionStorage storage;
    readonly Dictionary<Guid, ImportFile> files;
    int closed;
    int importing;

    public ImportServiceSession(string owner, ImportMount mount, IImportSessionStorage storage,
        IEnumerable<string> fileNames)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        this.owner = owner;
        this.mount = mount;
        this.storage = storage;
        files = fileNames.Select(name => new ImportFile(Guid.NewGuid(), name)).ToDictionary(file => file.Id);
    }

    public IReadOnlyList<ImportFile> List(string authenticatedCaller)
    {
        EnsureOwner(authenticatedCaller);
        EnsureCurrent(CancellationToken.None);
        return files.Values.ToArray();
    }

    public async Task<ImportSnapshot> ReadAsync(string authenticatedCaller, Guid fileId, CancellationToken cancellationToken)
    {
        EnsureOwner(authenticatedCaller);
        EnsureCurrent(cancellationToken);
        if (!files.TryGetValue(fileId, out var file))
            throw new UnauthorizedAccessException("File ID does not belong to this import session.");

        using var handle = storage.OpenRead(mount, file.Name);
        byte[] bytes = await LabPngSnapshot.ReadAsync(handle, IsCurrent, cancellationToken).ConfigureAwait(false);
        var snapshot = new ImportSnapshot(bytes, DemoFixtureManifest.Hash(bytes));
        EnsureCurrent(cancellationToken);
        return snapshot;
    }

    public async Task<DemoRun> ImportAsync(string authenticatedCaller, IEnumerable<Guid> fileIds,
        DemoImport import, CancellationToken cancellationToken)
    {
        EnsureOwner(authenticatedCaller);
        EnsureCurrent(cancellationToken);
        var selected = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (Guid id in fileIds.Distinct())
        {
            if (!files.TryGetValue(id, out var file))
                throw new UnauthorizedAccessException("File ID does not belong to this import session.");
            selected.Add(file.Name, id);
        }
        if (selected.Count == 0) throw new ArgumentException("Select at least one file.", nameof(fileIds));
        if (Interlocked.CompareExchange(ref importing, 1, 0) != 0)
            throw new InvalidOperationException("Import session is already in use.");
        try
        {
            var origin = new DemoOrigin(false, mount.AttachmentId, DecisionReason.AllowedOnce);
            return await import.RunUsbPngAsync(selected.Keys,
                async (name, token) => (await ReadAsync(authenticatedCaller, selected[name], token).ConfigureAwait(false)).Bytes,
                IsCurrent, origin, cancellationToken).ConfigureAwait(false);
        }
        finally { Close(); }
    }

    public bool IsCurrent() => Volatile.Read(ref closed) == 0 && storage.IsCurrent(mount);

    public void Close() => Interlocked.Exchange(ref closed, 1);

    void EnsureOwner(string authenticatedCaller)
    {
        if (!string.Equals(owner, authenticatedCaller, StringComparison.Ordinal))
            throw new UnauthorizedAccessException("Caller does not own this import session.");
    }

    void EnsureCurrent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsCurrent()) throw new OperationCanceledException("Import session is no longer current.", cancellationToken);
    }
}
