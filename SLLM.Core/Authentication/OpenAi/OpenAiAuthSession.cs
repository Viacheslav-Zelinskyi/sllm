namespace SLLM.Core.Authentication.OpenAI;

public class OpenAiAuthSession
{
    public required string ClientId { get; init; }

    public required string Subject { get; init; }

    public required string AccessToken { get; init; }

    public required string RefreshToken { get; init; }

    public required string IdToken { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public required string[] Scopes { get; init; }

    public string? Email { get; init; }

    public bool IsExpired =>
        DateTimeOffset.UtcNow >= ExpiresAt;

    public bool RequiresRefresh =>
        DateTimeOffset.UtcNow.AddMinutes(1) >= ExpiresAt;
}