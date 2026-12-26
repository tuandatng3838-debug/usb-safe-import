using UsbGuard.Helper;
using Xunit;

namespace UsbGuard.Tests;

public sealed class WindowsDevicePolicyBackendTests
{
    const string Pny = @"USBSTOR\DISK&VEN_PNY&PROD_USB_FLASH_DRIVE&REV_8.07\00000001&0";
    const string Lexar = @"USBSTOR\DISK&VEN_LEXAR&PROD_USB_FLASH_DRIVE&REV_\0000000000000002&0";

    [Theory]
    [InlineData(Pny, true)]
    [InlineData(Lexar, true)]
    [InlineData(@"USB\VID_1234&PID_1234\HID", false)]
    [InlineData(@"SCSI\DISK&VEN_VBOX\SYSTEM", false)]
    [InlineData(@"USBSTOR\DISK&VEN_PNY&PROD_USB_FLASH_DRIVE&REV_8.07\*", false)]
    [InlineData(@"USBSTOR\DISK&VEN_PNY&PROD_USB_FLASH_DRIVE&REV_8.07\00000001&0\OTHER", false)]
    public void OnlyExactStorageInstancesAreSupported(string target, bool valid) =>
        Assert.Equal(valid, StorageTarget.IsExactStorageInstance(target));
}
