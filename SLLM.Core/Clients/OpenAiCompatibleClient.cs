using SLLM.Core.Configuration;
using SLLM.Core.Interfaces;
using SLLM.Core.Models;
using SLLM.Core.Models.OpenAI;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SLLM.Core.Clients;

public class OpenAiCompatibleClient : ILlmClient
{
    private readonly HttpClient _httpClient;
    private readonly ProviderOptions _options;
    private readonly string _modelId;
    private readonly string? _apiKey;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition =
                JsonIgnoreCondition.WhenWritingNull
        };

    public OpenAiCompatibleClient(
        HttpClient httpClient,
        ProviderOptions options,
        string modelId,
        string? apiKey)
    {
        _httpClient = httpClient;
        _options = options;
        _modelId = modelId;
        _apiKey = apiKey;
    }

    public async IAsyncEnumerable<string> GetAnswerAsync(
        IReadOnlyList<ChatMessage> messages,
        [EnumeratorCancellation]
        CancellationToken cancellationToken = default)
    {
        if (messages.Count == 0)
        {
            yield break;
        }

        var body = BuildRequest(messages);

        string url =
            $"{_options.BaseUrl.TrimEnd('/')}/chat/completions";

        using var request = new HttpRequestMessage(
            HttpMethod.Post, url);

        if (!string.IsNullOrWhiteSpace(_apiKey))
        {
            request.Headers.Authorization =
                new AuthenticationHeaderValue(
                    "Bearer", _apiKey);
        }

        request.Headers.Accept.Add(
            new MediaTypeWithQualityHeaderValue(
                "text/event-stream"));

        request.Content = JsonContent.Create(
            body, options: JsonOptions);

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Provider returned HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }

        using var stream = await response.Content
            .ReadAsStreamAsync(cancellationToken);

        var parser = SseParser.Create(stream);

        bool completed = false;

        await foreach (var item in parser
            .EnumerateAsync(cancellationToken))
        {
            if (item.Data.Trim() == "[DONE]")
            {
                completed = true;
                break;
            }

            var result = JsonSerializer
                .Deserialize<OpenAiResponse>(
                    item.Data, JsonOptions);

            if (result?.Error != null)
            {
                throw new InvalidOperationException(
                    result.Error.Message
                        ?? "Provider generation failed.");
            }

            var choice = result?.Choices?.FirstOrDefault();

            if (choice == null)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(choice.Delta?.Content))
            {
                yield return choice.Delta.Content;
            }

            if (choice.FinishReason == "stop")
            {
                completed = true;
            }
            else if (!string.IsNullOrEmpty(choice.FinishReason))
            {
                throw new InvalidOperationException(
                    $"Generation stopped: {choice.FinishReason}");
            }
        }

        if (!completed)
        {
            throw new IOException(
                "Provider stream ended unexpectedly.");
        }
    }

    private OpenAiRequest BuildRequest(
        IReadOnlyList<ChatMessage> messages)
    {
        return new OpenAiRequest
        {
            Model = _modelId,
            Stream = true,

            Messages = messages.Select(message =>
                new OpenAiMessage
                {
                    Role = message.Role switch
                    {
                        MessageRole.System => "system",
                        MessageRole.User => "user",
                        MessageRole.Assistant => "assistant",

                        _ => throw new NotSupportedException(
                            $"Unsupported role: {message.Role}")
                    },

                    Content = message.Content
                }).ToList()
        };
    }
}