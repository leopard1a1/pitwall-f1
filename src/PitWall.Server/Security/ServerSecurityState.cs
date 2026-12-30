using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;

namespace PitWall.Server.Security;

public sealed class ServerSecurityState
{
    private readonly byte[] _csrfBytes = RandomNumberGenerator.GetBytes(32);

    public string CsrfToken { get; }

    public ServerSecurityState()
    {
        CsrfToken = WebEncoders.Base64UrlEncode(_csrfBytes);
    }

    public bool IsValidCsrfToken(string? candidate)
    {
        if (string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        byte[] decoded;
        try
        {
            decoded = WebEncoders.Base64UrlDecode(candidate);
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(decoded, _csrfBytes);
    }
}

