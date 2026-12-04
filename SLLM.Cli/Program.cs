using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SLLM.Cli.Application;
using SLLM.Cli.Extensions;
using SLLM.Core.Clients;
using SLLM.Core.Configuration;
using SLLM.Core.Interfaces;
using SLLM.Core.Services;
using SLLM.Core.Storage;
using System.Text;

Console.InputEncoding = Encoding.UTF8;
Console.OutputEncoding = Encoding.UTF8;

string dataPath = Path.Combine(
    Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),
    "SLLM");

Directory.CreateDirectory(dataPath);

string databasePath = Path.Combine(
    dataPath, "session.db");

var services = new ServiceCollection();

services.AddDbContextFactory<SllmDbContext>(options =>
{
    options.UseSqlite($"Data Source={databasePath}");
});

// Core
var apiKey = Environment.GetEnvironmentVariable(
    "GEMINI_API_KEY");

if (string.IsNullOrWhiteSpace(apiKey))
{
    throw new InvalidOperationException(
        "GEMINI_API_KEY is not configured.");
}

services.AddSingleton(new GeminiOptions
{
    ApiKey = apiKey,
    Model = "gemini-3.5-flash-lite"
});

services.AddSingleton<HttpClient>();

services.AddSingleton<ILlmClient, GeminiClient>();
services.AddSingleton<ChatService>();
services.AddSingleton<SessionManager>();

// CLI
services.AddCli();

using var serviceProvider = services.BuildServiceProvider();

var factory = serviceProvider
    .GetRequiredService<IDbContextFactory<SllmDbContext>>();

using (var db = factory.CreateDbContext())
{
    db.Initialize();
}

var app = serviceProvider
    .GetRequiredService<ConsoleApp>();

await app.RunAsync();