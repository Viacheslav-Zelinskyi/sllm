using SLLM.Core.Configuration;
using SLLM.Core.Models;
using SLLM.Core.Storage;

namespace SLLM.Core.Services;

public sealed class GenerationSettingsManager
{
    private readonly JsonFileStore<AppSettings> _store;

    public GenerationSettingsManager(
        JsonFileStore<AppSettings> store)
    {
        _store = store;
    }

    public GenerationOptions GetOptions(
        string providerId,
        string modelId)
    {
        var settings = _store.Load();

        if (settings.ModelGenerationOptions
                .TryGetValue(providerId, out var models) &&
            models.TryGetValue(modelId, out var options))
        {
            return options;
        }

        return new GenerationOptions();
    }

    public void SetOptions(
        string providerId,
        string modelId,
        GenerationOptions options)
    {
        var settings = _store.Load();

        if (!settings.ModelGenerationOptions
                .TryGetValue(providerId, out var models))
        {
            models = new Dictionary<string, GenerationOptions>();

            settings.ModelGenerationOptions.Add(
                providerId, models);
        }

        models[modelId] = options;

        _store.Save(settings);
    }

    public void SetReasoningEffort(
        string providerId,
        string modelId,
        ReasoningEffort? effort)
    {
        var current = GetOptions(providerId, modelId);

        var updated = new GenerationOptions
        {
            ReasoningEffort = effort,
            Temperature = current.Temperature,
            TopP = current.TopP,
            MaxOutputTokens = current.MaxOutputTokens
        };

        SetOptions(providerId, modelId, updated);
    }
}