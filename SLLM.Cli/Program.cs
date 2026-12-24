using Microsoft.Extensions.DependencyInjection;
using SLLM.Cli.Application;
using SLLM.Cli.Extensions;
using SLLM.Core.Extensions;
using System.Text;

Console.InputEncoding = Encoding.UTF8;
Console.OutputEncoding = Encoding.UTF8;

var services = new ServiceCollection();

services.AddCore();
services.AddCli();

using var serviceProvider = services.BuildServiceProvider();

serviceProvider.InitializeCore();

var app = serviceProvider.GetRequiredService<ConsoleApp>();

if (TerminalMode.UsePlain(args) || !serviceProvider.GetRequiredService<TuiApp>().TryRun())
    await app.RunAsync();