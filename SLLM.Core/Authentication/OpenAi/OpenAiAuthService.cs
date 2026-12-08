using SLLM.Core.Authentication.OpenAi;
using SLLM.Core.Configuration;
using SLLM.Core.Storage;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using static System.Collections.Specialized.BitVector32;

namespace SLLM.Core.Authentication.OpenAI;

public class OpenAiAuthService
{
    private const string AuthorizationEndpoint =
        "https://auth.openai.com/api/accounts/authorize";

    private const string TokenEndpoint =
        "https://auth.openai.com/api/accounts/oauth/token";

    private const string RedirectUri =
        "http://127.0.0.1:1455/auth/callback";

    private const string Resource =
        "https://api.openai.com/v1";

    private const string Scopes =
        "openid profile email offline_access " +
        "resource.invoke chatgpt.tokens.use.direct";

    private readonly HttpClient _httpClient;
    private readonly JsonFileStore<AppSettings> _settingsStore;
    private readonly OpenAiTokenValidator _tokenValidator;
    private readonly OpenAiTokenStore _tokenStore;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    public OpenAiAuthService(
        HttpClient httpClient,
        JsonFileStore<AppSettings> settingsStore,
        OpenAiTokenValidator tokenValidator,
        OpenAiTokenStore tokenStore)
    {
        _httpClient = httpClient;
        _settingsStore = settingsStore;
        _tokenValidator = tokenValidator;
        _tokenStore = tokenStore;
    }

    private static string BuildAuthorizationUrl(
        string hostId,
        string state,
        string nonce,
        string challenge)
    {
        var parameters = new Dictionary<string, string>
        {
            ["client_id"] = "dynamic_agent_client",
            ["agent_name_hint"] = "SLLM",
            ["ext_agent_host_id"] = hostId,

            ["response_type"] = "code",
            ["redirect_uri"] = RedirectUri,
            ["resource"] = Resource,
            ["scope"] = Scopes,

            ["state"] = state,
            ["nonce"] = nonce,

            ["code_challenge_method"] = "S256",
            ["code_challenge"] = challenge
        };

        string query = string.Join("&",
            parameters.Select(parameter =>
                $"{Uri.EscapeDataString(parameter.Key)}=" +
                $"{Uri.EscapeDataString(parameter.Value)}"));

        return $"{AuthorizationEndpoint}?{query}";
    }

    private static void OpenBrowser(string url)
    {
        using var process = Process.Start(
            new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
    }

    public async Task<string> AuthorizeAsync(
    CancellationToken cancellationToken = default)
    {
        var settings = _settingsStore.Load();

        string hostId = settings.HostId
            ?? throw new InvalidOperationException(
                "Host ID is not initialized.");

        string verifier = Pkce.GenerateRandomValue();
        string challenge = Pkce.CreateChallenge(verifier);

        string state = Pkce.GenerateRandomValue();
        string nonce = Pkce.GenerateRandomValue();

        string authorizationUrl = BuildAuthorizationUrl(
            hostId,
            state,
            nonce,
            challenge);

        using var timeout =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);

        timeout.CancelAfter(TimeSpan.FromMinutes(5));

        using var listener =
            new OAuthCallbackListener(RedirectUri);

        listener.Start();

        OpenBrowser(authorizationUrl);

        var callback = await listener.WaitForCallbackAsync(
            timeout.Token);

        if (!callback.TryGetValue("state", out var returnedState) ||
            !string.Equals(state, returnedState,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "OAuth state mismatch.");
        }

        if (callback.ContainsKey("error"))
        {
            throw new InvalidOperationException(
                "OAuth authorization was rejected.");
        }

        if (!callback.TryGetValue("code", out var code) ||
            string.IsNullOrWhiteSpace(code))
        {
            throw new InvalidOperationException(
                "Authorization code was not returned.");
        }

        if (!callback.TryGetValue("client_id", out var clientId) ||
            string.IsNullOrWhiteSpace(clientId) ||
            clientId == "dynamic_agent_client")
        {
            throw new InvalidOperationException(
                "Client registration failed.");
        }

        var tokens = await ExchangeCodeAsync(
            code,
            clientId,
            verifier,
            timeout.Token);

        var grantedScopes = tokens.Scope.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries);

        if (!grantedScopes.Contains("chatgpt.tokens.use.direct"))
        {
            throw new InvalidOperationException(
                "ChatGPT plan usage permission was not granted.");
        }

        var identity = await _tokenValidator.ValidateAsync(
            tokens.IdToken,
            clientId,
            nonce,
            timeout.Token);

        var session = new OpenAiAuthSession
        {
            ClientId = clientId,

            Subject = identity.FindFirst("sub")!.Value,

            Email = identity.FindFirst("email")?.Value,

            AccessToken = tokens.AccessToken,

            RefreshToken = tokens.RefreshToken,

            IdToken = tokens.IdToken,

            ExpiresAt = DateTimeOffset.
                UtcNow.
                AddSeconds(tokens.ExpiresIn),

            Scopes = grantedScopes
        };

        string credentialId = $"chatgpt:{session.ClientId}";

        _tokenStore.Save(credentialId, session);

        return credentialId;
    }

    private async Task<OpenAiTokenResponse> ExchangeCodeAsync(
    string code,
    string clientId,
    string verifier,
    CancellationToken cancellationToken = default)
    {
        using var content = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = clientId,
                ["code"] = code,
                ["code_verifier"] = verifier,
                ["redirect_uri"] = RedirectUri,
                ["resource"] = Resource
            });

        using var response = await _httpClient.PostAsync(
            TokenEndpoint,
            content,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Token exchange failed: HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }

        var tokens = await response.Content
            .ReadFromJsonAsync<OpenAiTokenResponse>(
                cancellationToken: cancellationToken);

        if (tokens == null ||
            string.IsNullOrWhiteSpace(tokens.AccessToken) ||
            string.IsNullOrWhiteSpace(tokens.RefreshToken) ||
            string.IsNullOrWhiteSpace(tokens.IdToken))
        {
            throw new InvalidOperationException(
                "Incomplete OAuth token response.");
        }

        return tokens;
    }

    private async Task<OpenAiTokenResponse> RefreshTokenAsync(
    OpenAiAuthSession session,
    CancellationToken cancellationToken = default)
    {
        using var content = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = session.ClientId,
                ["refresh_token"] = session.RefreshToken,
                ["resource"] = Resource
            });

        using var response = await _httpClient.PostAsync(
            TokenEndpoint,
            content,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Token refresh failed: HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }

        var tokens = await response.Content
            .ReadFromJsonAsync<OpenAiTokenResponse>(
                cancellationToken: cancellationToken);

        if (tokens == null ||
            string.IsNullOrWhiteSpace(tokens.AccessToken) ||
            string.IsNullOrWhiteSpace(tokens.RefreshToken) ||
            tokens.ExpiresIn <= 0)
        {
            throw new InvalidOperationException(
                "Invalid token refresh response.");
        }

        return tokens;
    }

    public async Task<string> GetAccessTokenAsync(
    string credentialId,
    CancellationToken cancellationToken = default)
    {
        await _refreshLock.WaitAsync(cancellationToken);

        try
        {
            var session = _tokenStore.Load(credentialId)
                ?? throw new InvalidOperationException(
                    "ChatGPT authorization is missing.");

            if (!session.RequiresRefresh)
            {
                return session.AccessToken;
            }

            var tokens = await RefreshTokenAsync(
                session,
                cancellationToken);

            var scopes = string.IsNullOrWhiteSpace(tokens.Scope)
                ? session.Scopes
                : tokens.Scope.Split(
                    ' ',
                    StringSplitOptions.RemoveEmptyEntries);

            if (!scopes.Contains("chatgpt.tokens.use.direct"))
            {
                throw new InvalidOperationException(
                    "ChatGPT plan permission is missing.");
            }

            var refreshedSession = new OpenAiAuthSession
            {
                ClientId = session.ClientId,
                Subject = session.Subject,
                Email = session.Email,

                AccessToken = tokens.AccessToken,
                RefreshToken = tokens.RefreshToken,

                IdToken = session.IdToken,

                ExpiresAt = DateTimeOffset.UtcNow
                    .AddSeconds(tokens.ExpiresIn),

                Scopes = scopes
            };

            _tokenStore.Save(credentialId, refreshedSession);

            return refreshedSession.AccessToken;
        }
        finally
        {
            _refreshLock.Release();
        }
    }
}