using Microsoft.Data.Sqlite;

namespace UsbGuard.Core;

public sealed class DeviceTrustStore
{
    readonly string connectionString;

    public DeviceTrustStore(string databasePath)
    {
        connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();
        using var connection = Open();
        using var command = connection.CreateCommand();
        // Existing model/serial rows remain available to audit. Only explicit v2 approvals grant import.
        command.CommandText = "CREATE TABLE IF NOT EXISTS remembered_devices_v2 (identity_key TEXT PRIMARY KEY NOT NULL)";
        command.ExecuteNonQuery();
    }

    SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    public bool IsRemembered(DeviceSnapshot device)
    {
        if (device.IdentityKey is not string key) return false;
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM remembered_devices_v2 WHERE identity_key=$key";
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() is not null;
    }

    public void SetRemembered(DeviceSnapshot device, bool remember)
    {
        if (device.IdentityKey is not string key)
            throw new InvalidOperationException("Thiết bị thiếu VID, PID hoặc serial để ghi nhớ.");
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = remember
            ? "INSERT OR IGNORE INTO remembered_devices_v2(identity_key) VALUES ($key)"
            : "DELETE FROM remembered_devices_v2 WHERE identity_key=$key";
        command.Parameters.AddWithValue("$key", key);
        command.ExecuteNonQuery();
    }
}
