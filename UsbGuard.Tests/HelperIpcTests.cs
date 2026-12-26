using UsbGuard.Core.Helper;
using Xunit;

namespace UsbGuard.Tests;

public sealed class HelperIpcTests
{
    [Fact]
    public async Task BoundedFrameRoundTripsAndPipeNamesAreFixed()
    {
        Assert.True(HelperIpc.ValidPipeName(HelperIpc.NewPipeName()));
        Assert.False(HelperIpc.ValidPipeName(@"\\server\pipe\UsbGuard.Helper.foo"));
        using var stream = new MemoryStream();
        await HelperIpc.WriteAsync(stream, "USBSTOR\\DISK", CancellationToken.None);
        stream.Position = 0;
        Assert.Equal("USBSTOR\\DISK", await HelperIpc.ReadAsync(stream, CancellationToken.None));
        await Assert.ThrowsAsync<IOException>(() => HelperIpc.WriteAsync(stream, new string('x', 1025), CancellationToken.None));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1025)]
    public async Task InvalidLengthRejectedBeforePayload(int length)
    {
        using var stream = new MemoryStream(BitConverter.GetBytes(length));
        await Assert.ThrowsAsync<IOException>(() => HelperIpc.ReadAsync(stream, CancellationToken.None));
    }
}
