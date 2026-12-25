using System.Security.Cryptography;
using System.Text;

namespace NNA.Engineering.TeamFloor.Application.Common.Security;

/// <summary>Checks a caller's key in constant time, without leaking the key's length either.</summary>
public static class ApiKey
{
    /// <summary>The header a caller sends its key in.</summary>
    public const string Header = "x-api-key";

    public static bool Matches(string? given, string expected)
    {
        if (string.IsNullOrEmpty(given) || string.IsNullOrEmpty(expected))
        {
            return false;
        }

        // Hashing first gives both sides the same length, so the compare's time says nothing about the key.
        var a = SHA256.HashData(Encoding.UTF8.GetBytes(given));
        var b = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        return CryptographicOperations.FixedTimeEquals(a, b);
    }
}
