using SLLM.Core.Configuration;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SLLM.Core.Services;

public class ProviderTemplateService
{
    private const string ResourcePrefix =
        "SLLM.Core.Configuration.Templates.Providers.";

    private const string ResourceExtension = ".json";

    private readonly Assembly _assembly =
        typeof(ProviderTemplateService).Assembly;

    private static readonly JsonSerializerOptions JsonOptions =
        new()
        {
            PropertyNameCaseInsensitive = true,
            Converters =
            {
                new JsonStringEnumConverter()
            }
        };

    public IReadOnlyList<string> GetTemplates()
    {
        return _assembly.GetManifestResourceNames()
            .Where(name =>
                name.StartsWith(ResourcePrefix, StringComparison.Ordinal) &&
                name.EndsWith(ResourceExtension, StringComparison.Ordinal))
            .Select(name =>
                name[ResourcePrefix.Length..^ResourceExtension.Length])
            .OrderBy(name => name)
            .ToList();
    }

    public ProviderTemplate GetTemplate(string templateId)
    {
        string resourceName =
            $"{ResourcePrefix}{templateId}{ResourceExtension}";

        using var stream =
            _assembly.GetManifestResourceStream(resourceName);

        if (stream == null)
        {
            throw new KeyNotFoundException(
                $"Provider template '{templateId}' not found.");
        }

        return JsonSerializer.Deserialize<ProviderTemplate>(
            stream, JsonOptions)
            ?? throw new InvalidOperationException(
                $"Provider template '{templateId}' is invalid.");
    }
}