using Microsoft.Extensions.DependencyInjection;
using SLLM.Cli.Application;
using SLLM.Cli.Commands;
using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Models;
using SLLM.Cli.Presentation;

namespace SLLM.Cli.Extensions;

public static class CliServiceExtensions
{
    public static IServiceCollection AddCli(
        this IServiceCollection services)
    {
        services.AddSingleton<CliState>();
        services.AddSingleton<ConsoleRenderer>();
        services.AddSingleton<ConsoleApp>();
        services.AddSingleton<CommandRouter>();

        services.AddSingleton<ICliCommand, ExitCommand>();
        services.AddSingleton<ICliCommand, HelpCommand>();
        services.AddSingleton<ICliCommand, NewSessionCommand>();
        services.AddSingleton<ICliCommand, ListSessionsCommand>();
        services.AddSingleton<ICliCommand, ResumeSessionCommand>();
        services.AddSingleton<ICliCommand, RenameSessionCommand>();
        services.AddSingleton<ICliCommand, DeleteSessionCommand>();
        services.AddSingleton<ICliCommand, ClearCommand>();

        return services;
    }
}