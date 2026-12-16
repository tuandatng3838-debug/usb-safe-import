namespace UsbGuard.Core;

/// <summary>Tracks mounted volumes and one-time approvals on the UI thread.</summary>
public sealed class AttachmentSessions
{
    readonly Dictionary<string, DeviceSnapshot> current = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<Guid> allowedOnce = new();

    readonly object changeLock = new();
    readonly Queue<string?> pendingChanges = new();
    readonly Dictionary<string, long> rootRevisions = new(StringComparer.OrdinalIgnoreCase);
    long revision;
    long unknownRootRevision;

    internal long Revision
    {
        get { lock (changeLock) return revision; }
    }

    internal void RecordVolumeChange(string? root)
    {
        lock (changeLock)
        {
            revision++;
            if (root is null) unknownRootRevision = revision;
            else rootRevisions[root.TrimEnd('\\')] = revision;
            pendingChanges.Enqueue(root);
        }
    }

    // Volume events are recorded on background threads. Apply them on the UI thread.
    internal bool TryApplyVolumeChange(out string? root)
    {
        lock (changeLock)
        {
            if (!pendingChanges.TryDequeue(out root)) return false;
        }
        Invalidate(root);
        return true;
    }

    internal T ReadObservation<T>(Func<T> read, string? root)
    {
        try { return read(); }
        catch
        {
            RecordVolumeChange(root);
            throw;
        }
    }

    internal (long Unknown, long Root) VolumeRevision(string root)
    {
        lock (changeLock) return (unknownRootRevision, rootRevisions.GetValueOrDefault(root.TrimEnd('\\')));
    }

    internal bool IsCurrentVolume(DeviceSnapshot device, (long Unknown, long Root) expected, IUsbDeviceSource source) =>
        source.CanObserveVolumeChanges &&
        device is { VolumeRoot: string root, VolumeId: string volumeId } &&
        expected == VolumeRevision(root) &&
        string.Equals(volumeId, source.GetVolumeId(root), StringComparison.OrdinalIgnoreCase) &&
        source.CanObserveVolumeChanges && expected == VolumeRevision(root);

    public IReadOnlyList<DeviceSnapshot> Refresh(IEnumerable<DeviceSnapshot> volumes)
    {
        var next = new Dictionary<string, DeviceSnapshot>(StringComparer.OrdinalIgnoreCase);
        foreach (var volume in volumes)
        {
            if (volume.VolumeRoot is not string root) continue;

            Guid session = current.TryGetValue(root, out var previous) && Matches(previous, volume)
                ? previous.SessionId
                : Guid.NewGuid();
            next.Add(root, volume with { SessionId = session });
        }

        current.Clear();
        foreach (var (root, volume) in next) current.Add(root, volume);

        var live = current.Values.Where(volume => volume.VolumeReadable).Select(volume => volume.SessionId).ToHashSet();
        allowedOnce.IntersectWith(live);
        return current.Values.ToArray();
    }

    public void Invalidate(string? root)
    {
        if (root is null)
        {
            current.Clear();
            allowedOnce.Clear();
        }
        else if (current.Remove(root.TrimEnd('\\') + "\\", out var former))
        {
            allowedOnce.Remove(former.SessionId);
        }
    }

    public bool AllowOnce(Guid session) =>
        current.Values.Any(volume => volume.SessionId == session && volume.VolumeReadable) &&
        allowedOnce.Add(session);

    public bool HasAllowance(Guid session) => allowedOnce.Contains(session);

    public bool IsReadable(Guid session) =>
        current.Values.Any(volume => volume.SessionId == session && volume.VolumeReadable);

    public bool ConsumeAllowance(Guid session) => allowedOnce.Remove(session);

    public DecisionReason? BeginImport(Guid session, bool remembered, bool monitoringAvailable = true)
    {
        if (!monitoringAvailable)
        {
            Invalidate(null);
            return null;
        }
        var device = current.Values.FirstOrDefault(volume => volume.SessionId == session);
        if (device is null) return null;
        var decision = DevicePolicy.Evaluate(device, new(remembered, HasAllowance(session) ? session : null));
        if (decision.Action != ImportAction.Allow) return null;
        if (decision.Reason == DecisionReason.AllowedOnce) ConsumeAllowance(session);
        return decision.Reason;
    }

    public static bool Matches(DeviceSnapshot previous, DeviceSnapshot observed) =>
        string.Equals(previous.VolumeRoot, observed.VolumeRoot, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(previous.VolumeId, observed.VolumeId, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(previous.PnpInstanceId, observed.PnpInstanceId, StringComparison.OrdinalIgnoreCase) &&
        previous.IdentityKey == observed.IdentityKey &&
        previous.VolumeReadable == observed.VolumeReadable;
}
