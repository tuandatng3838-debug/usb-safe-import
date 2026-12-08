using Microsoft.Data.Sqlite;
using UsbGuard.Core;
using Xunit;

namespace UsbGuard.Tests;

public class DevicePolicyTests
{
    readonly DeviceSnapshot device = new(Guid.NewGuid(), "USB-PNP", "0a1b", "c123", "Serial-01", "E:", true);

    [Fact]
    public void UnknownUsbRequiresApproval() =>
        Assert.Equal(ImportAction.Block, DevicePolicy.Evaluate(device, new(false, null)).Action);

    [Fact]
    public void RememberedUsbUsesFullIdentity()
    {
        Assert.Equal(ImportAction.Allow, DevicePolicy.Evaluate(device, new(true, null)).Action);
        Assert.Equal(device.IdentityKey, (device with { VendorId = "0A1B" }).IdentityKey);
        Assert.NotEqual(device.IdentityKey, (device with { ProductId = "C124" }).IdentityKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void MissingSerialRequiresPerSessionApproval(string? serial)
    {
        var incomplete = device with { Serial = serial };
        Assert.Null(incomplete.IdentityKey);
        Assert.Equal(ImportAction.Block, DevicePolicy.Evaluate(incomplete, new(true, null)).Action);
        Assert.Equal(ImportAction.Allow, DevicePolicy.Evaluate(incomplete, new(false, device.SessionId)).Action);
    }

    [Fact]
    public void ReconnectOrLetterReuseExpiresAllowance()
    {
        var policy = new PolicySnapshot(false, device.SessionId);
        Assert.Equal(ImportAction.Allow, DevicePolicy.Evaluate(device, policy).Action);
        Assert.Equal(ImportAction.Block, DevicePolicy.Evaluate(device with { SessionId = Guid.NewGuid() }, policy).Action);
        Assert.Equal(ImportAction.Block, DevicePolicy.Evaluate(device with { SessionId = Guid.NewGuid(), Serial = "Other" }, policy).Action);
    }

    [Fact]
    public void MissingVolumeOrSessionBlocksImport()
    {
        var policy = new PolicySnapshot(true, device.SessionId);
        Assert.Equal(ImportAction.Block, DevicePolicy.Evaluate(device with { VolumeReadable = false }, policy).Action);
        Assert.Equal(ImportAction.Block, DevicePolicy.Evaluate(device with { VolumeRoot = null }, policy).Action);
        Assert.Equal(ImportAction.Block, DevicePolicy.Evaluate(device with { SessionId = Guid.Empty }, policy).Action);
    }

    [Fact]
    public void RejectRequiresUnprotectedPnpTarget()
    {
        var request = new PolicySnapshot(false, null, true);
        Assert.Equal(device.PnpInstanceId, DevicePolicy.Evaluate(device, request).WindowsTarget);
        Assert.Null(DevicePolicy.Evaluate(device, request with { ProtectedBaseline = true }).WindowsTarget);
        Assert.Null(DevicePolicy.Evaluate(device with { PnpInstanceId = "" }, request).WindowsTarget);
    }

    [Fact]
    public void LegacyApprovalRequiresReconfirmationAndForgetSurvivesRestart()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
        try
        {
            using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
            {
                connection.Open();
                using var cmd = connection.CreateCommand();
                cmd.CommandText = "CREATE TABLE devices(model TEXT, serial TEXT, trusted INTEGER); INSERT INTO devices VALUES ('USB','Serial-01',1)";
                cmd.ExecuteNonQuery();
            }
            var store = new DeviceTrustStore(path);
            Assert.False(store.IsRemembered(device));
            store.SetRemembered(device, true);
            Assert.True(new DeviceTrustStore(path).IsRemembered(device));
            Assert.False(store.IsRemembered(device with { ProductId = "C124" }));
            store.SetRemembered(device, false);
            Assert.False(new DeviceTrustStore(path).IsRemembered(device));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }
}
