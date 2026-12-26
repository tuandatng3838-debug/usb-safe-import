using System.Buffers.Binary;
using System.Text.Json;

namespace UsbGuard.Core;

internal sealed record ServiceImportResult(DemoRun Run, Dictionary<DemoFixtureId, byte[]> Outputs);

internal static class ImportServiceProtocol
{
    public const string ServiceName = "UsbGuardImportService";
    public const string PipeName = "UsbGuard.ImportService.v1";
    public const int MaximumRequest = 16 * 1024;
    public const int MaximumResponse = 4 * 1024 * 1024;

    public static async Task WriteAsync<T>(Stream stream, T value, int limit, CancellationToken token)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(value);
        if (payload.Length > limit) throw new InvalidDataException("Import service message too large.");
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, token).ConfigureAwait(false);
        await stream.WriteAsync(payload, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }

    public static async Task<T> ReadAsync<T>(Stream stream, int limit, CancellationToken token)
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > limit) throw new InvalidDataException("Invalid import service message length.");
        byte[] payload = new byte[length];
        await stream.ReadExactlyAsync(payload, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(payload) ?? throw new InvalidDataException("Empty import service message.");
    }
}
