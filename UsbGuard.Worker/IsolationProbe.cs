using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace UsbGuard.Worker;

internal static class IsolationProbe
{
    public static int Run(string port)
    {
        if (!ushort.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out ushort number) || number == 0)
            return 2;
        var code = new DirectoryInfo(AppContext.BaseDirectory);
        if (code.Name != "Code" || code.Parent is not { } root ||
            !root.Name.StartsWith("UsbGuard-worker-", StringComparison.Ordinal))
            return 2;

        Console.WriteLine("File=" + TryRead(Path.Combine(root.FullName, "outside-sentinel.txt")));
        Console.WriteLine("Loopback=" + TryConnect(number));
        return 0;
    }

    static string TryRead(string path)
    {
        try
        {
            using var input = File.OpenRead(path);
            input.ReadByte();
            return "ALLOWED";
        }
        catch (UnauthorizedAccessException) { return "DENIED"; }
        catch (IOException ex) { return $"INCONCLUSIVE:0x{ex.HResult:X8}"; }
    }

    static string TryConnect(int port)
    {
        try
        {
            using var attempt = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), attempt.Token).AsTask().GetAwaiter().GetResult();
            return "ALLOWED";
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AccessDenied) { return "DENIED"; }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut) { return "TIMEOUT"; }
        catch (SocketException ex) { return $"INCONCLUSIVE:{ex.ErrorCode}"; }
        catch (OperationCanceledException) { return "TIMEOUT"; }
    }
}
