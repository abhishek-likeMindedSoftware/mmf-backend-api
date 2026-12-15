using System.Security.Cryptography;
using System.Text;

namespace MyMassFuture.Application.Common;

/// <summary>
/// Random tokens and their SHA-256 hashes. Refresh, verification, reset and invite tokens are stored as hashes only
/// (CLAUDE.md); the token itself exists only in the cookie or the email.
/// </summary>
public static class SecureToken
{
    /// <summary>Bytes of randomness in a new token (256 bits, MASTER_PLAN.md section 5.2).</summary>
    public const int ByteLength = 32;

    /// <summary>A new random token, base64url without padding (43 characters).</summary>
    public static string Create()
    {
        Span<byte> bytes = stackalloc byte[ByteLength];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>SHA-256 of the value as 64 lower-case hex characters.</summary>
    public static string Hash(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }
}
