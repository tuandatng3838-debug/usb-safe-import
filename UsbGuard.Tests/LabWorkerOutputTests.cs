using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public class LabWorkerOutputTests
{
    static DemoFixture Png => DemoFixtures.Get(DemoFixtureId.GoldCircle);

    [Fact]
    public async Task CompletePixelsAreReturnedAfterSuccessfulExit()
    {
        byte[] pixels = DemoFixtureTests.InflatePixels(await DemoFixtures.ReadAsync(Png, CancellationToken.None));
        using var output = new MemoryStream(pixels);

        Assert.Equal(pixels, await LabWorkerOutput.ReadAsync(output, Png.PixelByteCount,
            Png, () => Task.FromResult(0u), CancellationToken.None));
    }

    [Fact]
    public async Task SuccessfulExitDoesNotAcceptIncompletePixels()
    {
        using var output = new MemoryStream(new byte[Png.PixelByteCount - 1]);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            LabWorkerOutput.ReadAsync(output, Png.PixelByteCount, Png, () => Task.FromResult(0u), CancellationToken.None));

        Assert.Equal("Worker returned incomplete pixels.", error.Message);
    }

    [Fact]
    public async Task ExcessOutputIsRejectedBeforeWaitingForExit()
    {
        using var output = new MemoryStream(new byte[Png.PixelByteCount + 1]);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            LabWorkerOutput.ReadAsync(output, Png.PixelByteCount, Png,
                () => throw new InvalidOperationException("The broker waited for exit after exceeding its output quota."),
                CancellationToken.None));

        Assert.Equal("Worker output exceeds quota.", error.Message);
    }

    [Fact]
    public async Task CompleteOutputIsDiscardedOnFailedExit()
    {
        using var output = new MemoryStream(new byte[Png.PixelByteCount]);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            LabWorkerOutput.ReadAsync(output, Png.PixelByteCount, Png, () => Task.FromResult(1u), CancellationToken.None));

        Assert.Contains("0x00000001", error.Message);
    }

    [Fact]
    public async Task OfficeFormatExitIsPreservedAfterPartialOutput()
    {
        using var output = new MemoryStream("partial"u8.ToArray());
        var fixture = DemoFixtures.Get(DemoFixtureId.PlainDocx);
        var error = await Assert.ThrowsAsync<OfficeFormatException>(() =>
            LabWorkerOutput.ReadAsync(output, DemoOfficePackage.MaxPayload, fixture,
                () => Task.FromResult((uint)OfficeFailure.Unsupported), CancellationToken.None));

        Assert.Equal(OfficeFailure.Unsupported, error.Failure);
    }

    [Fact]
    public async Task CancelledReadDiscardsPartialOutput()
    {
        using var deadline = new CancellationTokenSource();
        using var output = new PausingOutput();
        var response = LabWorkerOutput.ReadAsync(output, Png.PixelByteCount, Png,
            () => throw new InvalidOperationException("The broker waited for exit before EOF."), deadline.Token);

        await output.ReadingRemainder.Task.WaitAsync(TimeSpan.FromSeconds(5));
        deadline.Cancel();

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => response.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(deadline.Token, error.CancellationToken);
    }

    [Fact]
    public async Task CancellationWhileWaitingForExitDiscardsCompleteOutput()
    {
        using var deadline = new CancellationTokenSource();
        using var output = new MemoryStream(new byte[Png.PixelByteCount]);
        var exit = new TaskCompletionSource<uint>(TaskCreationOptions.RunContinuationsAsynchronously);
        var response = LabWorkerOutput.ReadAsync(output, Png.PixelByteCount, Png, () => exit.Task, deadline.Token);

        deadline.Cancel();
        exit.SetResult(0);

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => response.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(deadline.Token, error.CancellationToken);
    }

    sealed class PausingOutput() : MemoryStream([1])
    {
        internal TaskCompletionSource ReadingRemainder { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position < Length) return await base.ReadAsync(buffer, cancellationToken);
            ReadingRemainder.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }
}
