using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Rendering;
using SLLM.Core.Models;
using SLLM.Core.Services;

namespace SLLM.Cli.Commands;

public sealed class EffortCommand : ICliCommand
{
    private readonly ModelManager _modelManager;
    private readonly ProviderManager _providerManager;
    private readonly GenerationSettingsManager _generationSettings;
    private readonly ConsoleRenderer _console;

    public string Name => "/effort";

    public string Description =>
        "Show or change reasoning effort.";

    public EffortCommand(
        ModelManager modelManager,
        ProviderManager providerManager,
        GenerationSettingsManager generationSettings,
        ConsoleRenderer console)
    {
        _modelManager = modelManager;
        _providerManager = providerManager;
        _generationSettings = generationSettings;
        _console = console;
    }

    public Task ExecuteAsync(string[] args)
    {
        var providerId = _modelManager.ActiveProviderId;
        var modelId = _modelManager.ActiveModelId;

        if (providerId == null || modelId == null)
        {
            _console.WriteWarning("No active model.");

            return Task.CompletedTask;
        }

        var provider =
            _providerManager.GetProvider(providerId);

        if (provider == null ||
            !provider.Models.TryGetValue(modelId, out var model))
        {
            _console.WriteError(
                "Active model configuration was not found.");

            return Task.CompletedTask;
        }

        var options = _generationSettings.GetOptions(
            providerId, modelId);

        if (args.Length == 0)
        {
            _console.WriteMessage(
                $"Model: {modelId}");

            _console.WriteMessage(
                $"Current effort: " +
                $"{FormatEffort(options.ReasoningEffort)}");

            _console.WriteMessage(
                $"Default effort: " +
                $"{FormatEffort(model.DefaultEffort)}");

            _console.WriteMessage(
                $"Supported: {FormatSupported(model.SupportedEfforts)}");

            return Task.CompletedTask;
        }

        if (args.Length != 1)
        {
            _console.WriteWarning(
                "Usage: /effort [level|default]");

            return Task.CompletedTask;
        }

        if (args[0].Equals(
                "default",
                StringComparison.OrdinalIgnoreCase))
        {
            _generationSettings.SetReasoningEffort(
                providerId,
                modelId,
                null);

            _console.WriteMessage(
                $"Reasoning effort: default " +
                $"({FormatEffort(model.DefaultEffort)})");

            return Task.CompletedTask;
        }

        if (!Enum.TryParse<ReasoningEffort>(
                args[0],
                ignoreCase: true,
                out var effort) ||
            !Enum.IsDefined(effort) ||
            !effort.ToString().Equals(
                args[0],
                StringComparison.OrdinalIgnoreCase))
        {
            _console.WriteError(
                $"Unknown reasoning effort: {args[0]}");

            return Task.CompletedTask;
        }

        if (!model.SupportedEfforts.Contains(effort))
        {
            _console.WriteWarning(
                $"Model does not support {FormatEffort(effort)}.");

            _console.WriteMessage(
                $"Supported: {FormatSupported(model.SupportedEfforts)}");

            return Task.CompletedTask;
        }

        _generationSettings.SetReasoningEffort(
            providerId,
            modelId,
            effort);

        _console.WriteMessage(
            $"Reasoning effort: {FormatEffort(effort)}");

        return Task.CompletedTask;
    }

    private static string FormatEffort(
        ReasoningEffort? effort)
    {
        return effort?.ToString().ToLowerInvariant()
            ?? "default";
    }

    private static string FormatSupported(
        IEnumerable<ReasoningEffort> efforts)
    {
        var values = efforts
            .Select(effort => effort.ToString().ToLowerInvariant())
            .ToArray();

        return values.Length > 0
            ? string.Join(", ", values)
            : "none specified";
    }
}