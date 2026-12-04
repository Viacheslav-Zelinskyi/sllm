namespace SLLM.Core.Configuration;

public class GeminiOptions
{
    public string ApiKey { get; init; } = string.Empty;

    public string Model { get; init; } = "gemini-4-hydrogen";

    public string BaseUrl { get; init; } =
        "https://generativelanguage.googleapis.com/v1beta/";
}