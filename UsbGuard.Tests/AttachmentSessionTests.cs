using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public class AttachmentSessionTests
{
    readonly DeviceSnapshot volume = new(Guid.Empty, "USBSTOR\\DISK", "0102", "0304",
        "USB-100", @"E:\", true, "volume-1");

    [Fact]
    public void SameVolumeKeepsItsSessionAcrossRefresh()
    {
        var sessions = new AttachmentSessions();
        var first = Assert.Single(sessions.Refresh([volume]));
        Assert.NotEqual(Guid.Empty, first.SessionId);
        Assert.Equal(first, Assert.Single(sessions.Refresh([volume])));
    }

    [Fact]
    public void RemovalSignalRevokesGrantEvenIfTheSameDeviceIsAlreadyBack()
    {
        var sessions = new AttachmentSessions();
        var first = Assert.Single(sessions.Refresh([volume]));
        Assert.True(sessions.AllowOnce(first.SessionId));
        sessions.Invalidate("e:");
        var next = Assert.Single(sessions.Refresh([volume]));

        Assert.NotEqual(first.SessionId, next.SessionId);
        Assert.False(sessions.HasAllowance(first.SessionId));
        Assert.False(sessions.HasAllowance(next.SessionId));
    }

    [Fact]
    public void NewVolumeOrDiskAtSameLetterStartsANewSession()
    {
        var sessions = new AttachmentSessions();
        var first = Assert.Single(sessions.Refresh([volume]));
        var next = Assert.Single(sessions.Refresh([volume with { VolumeId = "volume-2" }]));
        var otherDisk = Assert.Single(sessions.Refresh([volume with { VolumeId = "volume-2", PnpInstanceId = "USBSTOR\\OTHER" }]));

        Assert.NotEqual(first.SessionId, next.SessionId);
        Assert.NotEqual(next.SessionId, otherDisk.SessionId);
    }

    [Fact]
    public void MissingOrUnreadableVolumeRevokesAllowance()
    {
        var sessions = new AttachmentSessions();
        var first = Assert.Single(sessions.Refresh([volume]));
        Assert.True(sessions.AllowOnce(first.SessionId));
        var unreadable = Assert.Single(sessions.Refresh([volume with { VolumeReadable = false }]));

        Assert.False(sessions.AllowOnce(unreadable.SessionId));
        Assert.False(sessions.HasAllowance(first.SessionId));
        Assert.Empty(sessions.Refresh([]));
        Assert.NotEqual(first.SessionId, Assert.Single(sessions.Refresh([volume])).SessionId);
    }

    [Fact]
    public void AllowanceCanBeConsumedOnlyOnce()
    {
        var sessions = new AttachmentSessions();
        var attached = Assert.Single(sessions.Refresh([volume]));
        Assert.True(sessions.AllowOnce(attached.SessionId));
        Assert.True(sessions.ConsumeAllowance(attached.SessionId));
        Assert.False(sessions.ConsumeAllowance(attached.SessionId));
    }
}
