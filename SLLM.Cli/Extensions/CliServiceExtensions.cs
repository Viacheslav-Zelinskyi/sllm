using Microsoft.Extensions.DependencyInjection;
using SLLM.Cli.Application;
using SLLM.Cli.Commands;
using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Models;
using SLLM.Cli.Rendering;

namespace SLLM.Cli.Extensions;

public static class CliServiceExtensions
{
    public static IServiceCollection AddCli(
        this IServiceCollection services)
    {
        services.AddSingleton<CliState>();
        services.AddSingleton<ConsoleRenderer>();
        services.AddSingleton<ConsoleApp>();
        services.AddSingleton<TuiApp>();
        services.AddSingleton<CommandRouter>();
        services.AddSingleton<GenerationRenderer>();
        services.AddSingleton<MarkdownRenderer>();
        services.AddSingleton<StreamingMarkdownBuffer>();
        services.AddSingleton<StatusBarRenderer>();

        services.AddSingleton<ICliCommand, ExitCommand>();
        services.AddSingleton<ICliCommand, HelpCommand>();
        services.AddSingleton<ICliCommand, NewSessionCommand>();
        services.AddSingleton<ICliCommand, ListSessionsCommand>();
        services.AddSingleton<ICliCommand, ResumeSessionCommand>();
        services.AddSingleton<ICliCommand, RenameSessionCommand>();
        services.AddSingleton<ICliCommand, DeleteSessionCommand>();
        services.AddSingleton<ICliCommand, ClearCommand>();
        services.AddSingleton<ICliCommand, ProviderCommand>();
        services.AddSingleton<ICliCommand, ProvidersCommand>();
        services.AddSingleton<ICliCommand, ModelCommand>();
        services.AddSingleton<ICliCommand, ModelsCommand>();
        services.AddSingleton<ICliCommand, EffortCommand>();
        services.AddSingleton<ICliCommand, WorkspaceCommand>();
        services.AddSingleton<ICliCommand, ToolCommand>();
        
        return services;
    }
}