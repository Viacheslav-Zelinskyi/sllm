using SLLM.Core.Interfaces;
using System.Text.Json;

namespace SLLM.Core.Authentication.OpenAI;

public sealed class OpenAiTokenStore
{
    private readonly ICredentialStore _credentialStore;

    public OpenAiTokenStore(
        ICredentialStore credentialStore)
    {
        _credentialStore = credentialStore;
    }

    public void Save(
        string credentialId,
        OpenAiAuthSession session)
    {
        var metadata = new SessionMetadata
        {
            ClientId = session.ClientId,
            Subject = session.Subject,
            Email = session.Email,
            ExpiresAt = session.ExpiresAt,
            Scopes = session.Scopes
        };

        _credentialStore.Set(
            $"{credentialId}:access",
            session.AccessToken);

        _credentialStore.Set(
            $"{credentialId}:refresh",
            session.RefreshToken);

        _credentialStore.Set(
            $"{credentialId}:identity",
            session.IdToken);

        _credentialStore.Set(
            $"{credentialId}:metadata",
            JsonSerializer.Serialize(metadata));
    }

    public OpenAiAuthSession? Load(string credentialId)
    {
        var metadataJson = _credentialStore.Get(
            $"{credentialId}:metadata");

        if (metadataJson == null)
        {
            return null;
        }

        var metadata =
            JsonSerializer.Deserialize<SessionMetadata>(
                metadataJson);

        var accessToken = _credentialStore.Get(
            $"{credentialId}:access");

        var refreshToken = _credentialStore.Get(
            $"{credentialId}:refresh");

        var idToken = _credentialStore.Get(
            $"{credentialId}:identity");

        if (metadata == null ||
            string.IsNullOrWhiteSpace(accessToken) ||
            string.IsNullOrWhiteSpace(refreshToken) ||
            string.IsNullOrWhiteSpace(idToken))
        {
            return null;
        }

        return new OpenAiAuthSession
        {
            ClientId = metadata.ClientId,
            Subject = metadata.Subject,
            Email = metadata.Email,
            ExpiresAt = metadata.ExpiresAt,
            Scopes = metadata.Scopes,

            AccessToken = accessToken,
            RefreshToken = refreshToken,
            IdToken = idToken
        };
    }

    public void Remove(string credentialId)
    {
        _credentialStore.Remove($"{credentialId}:access");
        _credentialStore.Remove($"{credentialId}:refresh");
        _credentialStore.Remove($"{credentialId}:identity");
        _credentialStore.Remove($"{credentialId}:metadata");
    }

    private sealed class SessionMetadata
    {
        public required string ClientId { get; init; }

        public required string Subject { get; init; }

        public string? Email { get; init; }

        public required DateTimeOffset ExpiresAt { get; init; }

        public required string[] Scopes { get; init; }
    }
}