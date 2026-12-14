using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public class UsbRootFilesTests
{
    const string Volume = @"\\?\Volume{9c4a9b4c-7a90-45ac-ba87-210b724c442f}\";

    [Theory]
    [InlineData(@"..\gold-circle.png")]
    [InlineData(@"sub\gold-circle.png")]
    [InlineData("sub/gold-circle.png")]
    [InlineData(@"C:\gold-circle.png")]
    [InlineData("gold-circle.png:extra")]
    [InlineData("gold-circle.png.")]
    public void ASelectionMustNameOneRootFile(string name)
    {
        Assert.Throws<InvalidDataException>(() => UsbRootFiles.SelectedPath(Volume, name));
    }

    [Fact]
    public void ADriveLetterCannotReplaceTheObservedVolumeId()
    {
        Assert.Throws<InvalidDataException>(() => UsbRootFiles.SelectedPath(@"E:\", "gold-circle.png"));
        Assert.Equal(Volume + "gold-circle.png", UsbRootFiles.SelectedPath(Volume, "gold-circle.png"));
    }

    [Fact]
    public void SnapshotHandleMustResolveToTheExactRootFileAndNotToAReparsePoint()
    {
        string expected = Volume + "gold-circle.png";
        Assert.True(UsbRootFiles.IsExpectedFile(expected, expected, FileAttributes.Archive));
        Assert.False(UsbRootFiles.IsExpectedFile(expected, expected, FileAttributes.ReparsePoint));
        Assert.False(UsbRootFiles.IsExpectedFile(expected, expected, FileAttributes.Directory));
        Assert.False(UsbRootFiles.IsExpectedFile(expected, Volume + @"sub\gold-circle.png", FileAttributes.Archive));
        Assert.False(UsbRootFiles.IsExpectedFile(expected, expected.Replace("9c4a9b4c", "8c4a9b4c"), FileAttributes.Archive));
    }
}
