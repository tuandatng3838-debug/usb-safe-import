using System.Buffers.Binary;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace UsbGuard.Core.Helper;

internal static class HelperIpc
{
    const string Prefix = "UsbGuard.Helper.";
    const int MaxBytes = 1024;
    static readonly UTF8Encoding Utf8 = new(false, true);
    public static string NewPipeName() => Prefix + Guid.NewGuid().ToString("N");
    public static bool ValidPipeName(string name) => name.StartsWith(Prefix, StringComparison.Ordinal) &&
        Guid.TryParseExact(name[Prefix.Length..], "N", out _);

    public static async Task WriteAsync(Stream stream, string text, CancellationToken token)
    {
        byte[] payload = Utf8.GetBytes(text);
        if (payload.Length > MaxBytes) throw new IOException("Helper message too large.");
        byte[] size = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(size, payload.Length);
        await stream.WriteAsync(size, token).ConfigureAwait(false);
        await stream.WriteAsync(payload, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }

    public static async Task<string> ReadAsync(Stream stream, CancellationToken token)
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is < 0 or > MaxBytes) throw new IOException("Invalid Helper message size.");
        byte[] payload = new byte[length];
        await stream.ReadExactlyAsync(payload, token).ConfigureAwait(false);
        try { return Utf8.GetString(payload); }
        catch (DecoderFallbackException error) { throw new IOException("Invalid Helper message.", error); }
    }

    public static uint ServerProcessId(NamedPipeClientStream pipe) =>
        GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint id) ? id : throw new IOException("Cannot identify Helper caller.");

    public static uint ClientProcessId(NamedPipeServerStream pipe) =>
        GetNamedPipeClientProcessId(pipe.SafePipeHandle, out uint id) ? id : throw new IOException("Cannot identify Helper process.");

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint id);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint id);
}
