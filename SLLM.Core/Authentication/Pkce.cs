using System.Security.Cryptography;
using System.Text;

namespace SLLM.Core.Authentication;

public static class Pkce
{
    public static string GenerateRandomValue()
    {
        return Base64Url(
            RandomNumberGenerator.GetBytes(32));
    }

    public static string CreateChallenge(string verifier)
    {
        byte[] hash = SHA256.HashData(
            Encoding.UTF8.GetBytes(verifier));

        return Base64Url(hash);
    }

    private static string Base64Url(byte[] bytes)
    {
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}