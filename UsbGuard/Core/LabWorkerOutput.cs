namespace UsbGuard.Core;

internal static class LabWorkerOutput
{
    internal static async Task<byte[]> ReadAsync(Stream output, int outputLimit, DemoFixture? fixture,
        Func<Task<uint>> waitForExit, CancellationToken token)
    {
        using var payload = new MemoryStream(outputLimit);
        var buffer = new byte[4096];
        int count;
        while ((count = await output.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) != 0)
        {
            if (payload.Length + count > outputLimit) throw new InvalidDataException("Worker output exceeds quota.");
            payload.Write(buffer, 0, count);
        }

        uint exit = await waitForExit().ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (fixture?.IsOffice == true && exit is >= (uint)OfficeFailure.Invalid and <= (uint)OfficeFailure.Unsupported)
            throw new OfficeFormatException((OfficeFailure)exit);
        if (exit != 0) throw new InvalidDataException($"AppContainer Worker exited with 0x{exit:X8}.");
        if (fixture is { IsOffice: false } && payload.Length != outputLimit)
            throw new InvalidDataException("Worker returned incomplete pixels.");
        return payload.ToArray();
    }
}
