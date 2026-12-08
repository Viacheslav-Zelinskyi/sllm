using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;

namespace SLLM.Core.Authentication.OpenAI;

public sealed class OpenAiTokenValidator
{
    private const string Issuer =
        "https://auth.openai.com";

    private const string MetadataAddress =
        $"{Issuer}/.well-known/openid-configuration";

    private readonly
        ConfigurationManager<OpenIdConnectConfiguration>
        _configurationManager;

    private readonly JsonWebTokenHandler _handler = new();

    public OpenAiTokenValidator(HttpClient httpClient)
    {
        _configurationManager =
            new ConfigurationManager<OpenIdConnectConfiguration>(
                MetadataAddress,
                new OpenIdConnectConfigurationRetriever(),
                new HttpDocumentRetriever(httpClient)
                {
                    RequireHttps = true
                });
    }

    public async Task<ClaimsIdentity> ValidateAsync(
        string idToken,
        string clientId,
        string nonce,
        CancellationToken cancellationToken = default)
    {
        var configuration = await _configurationManager
            .GetConfigurationAsync(cancellationToken);

        var parameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = Issuer,

            ValidateAudience = true,
            ValidAudience = clientId,

            ValidateLifetime = true,
            RequireExpirationTime = true,

            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = configuration.SigningKeys,

            ClockSkew = TimeSpan.FromMinutes(1)
        };

        var result = await _handler.ValidateTokenAsync(
            idToken, parameters);

        if (!result.IsValid || result.ClaimsIdentity == null)
        {
            throw new SecurityTokenValidationException(
                "OpenAI ID token validation failed.");
        }

        var identity = result.ClaimsIdentity;

        string? returnedNonce =
            identity.FindFirst("nonce")?.Value;

        if (!string.Equals(
                nonce,
                returnedNonce,
                StringComparison.Ordinal))
        {
            throw new SecurityTokenValidationException(
                "ID token nonce mismatch.");
        }

        string? subject = identity.FindFirst("sub")?.Value;

        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new SecurityTokenValidationException(
                "ID token subject is missing.");
        }

        return identity;
    }
}