using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Cloud.Core.Security;

/// <summary>Random secrets and their hashes. Only hashes are ever stored.</summary>
public static class Secrets
{
    public static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public static string NewConfirmationCode() => RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");

    public static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    public static bool Matches(string secret, string hash) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(secret)), Encoding.ASCII.GetBytes(hash));
}
