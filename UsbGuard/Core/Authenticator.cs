using System.Security.Cryptography;
using Windows.Security.Credentials.UI;

namespace UsbGuard.Core;

/// <summary>Lớp 0: Windows Hello (vân tay/mặt/PIN) + mật khẩu dự phòng.</summary>
public class Authenticator
{
    readonly Database _db;
    public Authenticator(Database db) => _db = db;

    public async Task<bool> WindowsHelloAsync(string message)
    {
        try
        {
            var avail = await UserConsentVerifier.CheckAvailabilityAsync();
            if (avail != UserConsentVerifierAvailability.Available) return false;
            var result = await UserConsentVerifier.RequestVerificationAsync(message);
            return result == UserConsentVerificationResult.Verified;
        }
        catch { return false; }
    }

    public bool HasPassword => !string.IsNullOrEmpty(_db.GetSetting("pwd"));

    public void SetPassword(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        _db.SetSetting("pwd", Convert.ToBase64String(salt) + ":" + Convert.ToBase64String(hash));
    }

    public bool CheckPassword(string password)
    {
        var stored = _db.GetSetting("pwd");
        if (string.IsNullOrEmpty(stored)) return false;
        var parts = stored.Split(':');
        byte[] salt = Convert.FromBase64String(parts[0]);
        byte[] expect = Convert.FromBase64String(parts[1]);
        byte[] actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(expect, actual);
    }
}
