namespace UsbGuard.Core;

internal sealed class PngInputLimitException() : IOException("Tệp vượt giới hạn đầu vào 20 MiB.");

public static class LabPngSnapshot
{
    public const int MaxInputBytes = 20 * 1024 * 1024;

    // Caller owns the already-open handle, verifies its volume and attachment,
    // and cancels the token on detach. The snapshot never reopens a drive letter.
    public static async Task<byte[]> ReadAsync(Stream verifiedHandle,
        Func<bool> sameAttachment, CancellationToken cancellationToken)
    {
        using var snapshot = new MemoryStream();
        byte[] buffer = new byte[65536];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!sameAttachment()) throw new IOException("USB attachment changed.");
            int count = await verifiedHandle.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (count == 0) break;
            if (snapshot.Length + count > MaxInputBytes) throw new PngInputLimitException();
            snapshot.Write(buffer, 0, count);
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (!sameAttachment()) throw new IOException("USB attachment changed.");
        return snapshot.ToArray();
    }
}
