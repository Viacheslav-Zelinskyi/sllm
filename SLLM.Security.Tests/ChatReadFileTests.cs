using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SLLM.Core.Authentication.OpenAI;
using SLLM.Core.Configuration;
using SLLM.Core.Factories;
using SLLM.Core.Models;
using SLLM.Core.Models.Events;
using SLLM.Core.Security;
using SLLM.Core.Security.FileSystem;
using SLLM.Core.Services;
using SLLM.Core.Storage;
using SLLM.Core.Tools.BuiltIn;
using SLLM.Core.Tools.Helpers;
using SLLM.Core.Tools.Services;
using SLLM.Core.Workspaces;

namespace SLLM.Security.Tests;

public sealed class ChatReadFileTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("sllm-chat-").FullName;
    private readonly WorkspaceManager _workspaces = new();
    private readonly ISecureFileSystem _fileSystem = new WindowsSecureFileSystem(
        new WorkspaceBoundary(new WindowsFileSystemInspector()));
    private Guid? _workspaceId;

    [Fact]
    public async Task ChatGptWorkspace_StrictSchemasAllowCreatingAndReadingAFile()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string workspace = OpenWorkspace();
        using var provider = new StreamingProvider(
            Call("create_file", "create", """{"path":"smoke.txt","content":"smoke test"}"""),
            Call("read_file", "read", """{"path":"smoke.txt"}"""),
            FinalAnswer(ProviderType.ChatGPT)) { Type = ProviderType.ChatGPT };
        using var http = new HttpClient(provider);
        var execution = new List<ExecutionEvent>();

        var events = await SendAsync(http, toolsEnabled: true, type: ProviderType.ChatGPT,
            additionalTool: new CreateFileTool(_workspaces, _fileSystem),
            editTool: new EditFileTool(_workspaces, _fileSystem), observeExecution: execution.Add);

        Assert.Equal(3, provider.Requests.Count);
        foreach (var request in provider.Requests)
        {
            var tools = request.GetProperty("tools").EnumerateArray().ToArray();
            Assert.Equal(new[] { "create_file", "edit_file", "read_file" },
                tools.Select(tool => tool.GetProperty("name").GetString()).Order());
            foreach (var tool in tools)
            {
                Assert.True(tool.GetProperty("strict").GetBoolean());
                var schema = tool.GetProperty("parameters");
                Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
                Assert.Equal(schema.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order(),
                    schema.GetProperty("required").EnumerateArray().Select(p => p.GetString()).Order());
            }
        }

        var succeeded = execution.OfType<ToolExecutionEvent>().Where(e => e.State == ToolExecutionState.Succeeded);
        Assert.Collection(succeeded,
            e => Assert.Equal("create_file", e.Name),
            e => Assert.Equal("read_file", e.Name));
        Assert.Equal("smoke test", File.ReadAllText(Path.Combine(workspace, "smoke.txt")));
        var result = ReadResponsesResult(provider.Requests[2].GetProperty("input").EnumerateArray().Last(), "read");
        Assert.True(result.GetProperty("success").GetBoolean());
        Assert.Contains("1 | smoke test", result.GetProperty("content").GetString());
        Assert.Equal(GenerationFinishReason.Stop, Assert.Single(events.OfType<GenerationCompletedEvent>()).Reason);

        static string Call(string name, string callId, string arguments) => Sse(JsonSerializer.Serialize(new
        {
            type = "response.completed",
            response = new { output = new[] { new { type = "function_call", name, call_id = callId, arguments } } }
        }));
    }

    [Fact]
    public async Task ExecutionObservations_ReportActualCreationAndFailureWithoutChangingProviderHistory()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string workspace = OpenWorkspace();
        const string content = "private marker\r\nlast line";
        string arguments = JsonSerializer.Serialize(new { path = "created.txt", content });
        using var provider = new StreamingProvider(Sse(JsonSerializer.Serialize(new
        {
            choices = new[] { new { delta = new { tool_calls = new[]
            {
                Call(0), Call(1)
            } }, finish_reason = "tool_calls" } }
        })), Answer);
        using var http = new HttpClient(provider);
        var execution = new List<ExecutionEvent>();

        var stream = await SendAsync(http, toolsEnabled: true, registerTool: false,
            additionalTool: new CreateFileTool(_workspaces, _fileSystem), observeExecution: execution.Add);

        Assert.DoesNotContain(stream, e => e is ExecutionEvent);
        Assert.Collection(execution,
            e => Assert.NotEqual(Guid.Empty, Assert.IsType<TurnStartedEvent>(e).UserMessageId),
            e => Assert.Equal(1, Assert.IsType<ModelIterationStartedEvent>(e).Number),
            e => Assert.Equal(GenerationFinishReason.ToolCall, Assert.IsType<ModelIterationFinishedEvent>(e).Reason),
            e => CheckTool(e, 1, ToolExecutionState.Running),
            e =>
            {
                var result = CheckTool(e, 1, ToolExecutionState.Succeeded);
                var preview = Assert.IsType<FileChangeObservation>(result.FileChange);
                Assert.Equal("created.txt", preview.RelativePath);
                Assert.Equal(FileChangeKind.Created, preview.Kind);
                Assert.Equal(FilePreviewKind.Text, preview.Preview);
                Assert.Equal(2, preview.AddedLines);
                Assert.Equal(0, preview.RemovedLines);
                Assert.True(preview.MissingFinalNewline);
                Assert.Equal(new[] { "private marker", "last line" }, preview.AddedContent);
                Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<string>>(preview.RemovedContent));
                Assert.Equal("File Created", result.Message);
            },
            e => CheckTool(e, 2, ToolExecutionState.Running),
            e =>
            {
                var result = CheckTool(e, 2, ToolExecutionState.Failed);
                Assert.Equal("file_already_exists", result.ErrorCode);
                Assert.Null(result.FileChange);
            },
            e => Assert.Equal(2, Assert.IsType<ModelIterationStartedEvent>(e).Number),
            e => Assert.Equal(GenerationFinishReason.Stop, Assert.IsType<ModelIterationFinishedEvent>(e).Reason));

        Assert.Equal(content, File.ReadAllText(Path.Combine(workspace, "created.txt")));
        var messages = provider.Requests[1].GetProperty("messages");
        Assert.False(ReadResult(messages[2], "call_0").TryGetProperty("fileChange", out _));
        Assert.DoesNotContain(content, string.Join(" ", execution));

        object Call(int index) => new
        {
            index, id = $"call_{index}", type = "function",
            function = new { name = CreateFileTool.ToolName, arguments }
        };

        static ToolExecutionEvent CheckTool(ExecutionEvent value, int number, ToolExecutionState state)
        {
            var tool = Assert.IsType<ToolExecutionEvent>(value);
            Assert.Equal(number, tool.Number);
            Assert.Equal(state, tool.State);
            return tool;
        }
    }

    [Theory]
    [InlineData("", 0, false)]
    [InlineData("x\n", 1, false)]
    [InlineData("\n\n", 2, false)]
    [InlineData("x\r\ny", 2, true)]
    [InlineData("\0binary", null, false)]
    public void FileCreationPreview_RecordsLineMetadataWithoutPreviewingBinaryContent(string content, int? lines, bool noFinalNewline)
    {
        var preview = FileChangeObserver.ObserveCreation("test.txt", content);
        Assert.Equal(lines is null ? FilePreviewKind.Binary : FilePreviewKind.Text, preview.Preview);
        Assert.Equal(lines, preview.AddedLines);
        Assert.Equal(noFinalNewline, preview.MissingFinalNewline);
        if (lines is null)
            Assert.Null(preview.AddedContent);
    }

    [Fact]
    public async Task InterleavedCalls_ReturnAllowedAndDeniedResultsWithMatchingIds()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string workspace = OpenWorkspace();
        File.WriteAllText(Path.Combine(workspace, "notes.txt"), "workspace notes");
        File.WriteAllText(Path.Combine(_root, "outside.txt"), "outside file contents");

        using var provider = new StreamingProvider(
            Sse(
                """{"choices":[{"delta":{"content":"Checking. ","tool_calls":[{"index":1,"id":"call_outside","type":"function","function":{"name":"read_file","arguments":"{\"path\":\"../out"}}]}}]}""",
                """{"choices":[{"delta":{"tool_calls":[{"index":0,"id":"call_inside","type":"function","function":{"name":"read_file","arguments":"{\"path\":\"notes"}},{"index":1,"function":{"arguments":"side.txt\"}"}}]}}]}""",
                """{"choices":[{"delta":{"tool_calls":[{"index":0,"function":{"arguments":".txt\"}"},"extra_content":{"google":{"thought_signature":"opaque compatibility signature"}}}]},"finish_reason":"tool_calls"}]}"""),
            Answer);
        using var http = new HttpClient(provider);

        var events = await SendAsync(http, toolsEnabled: true);

        Assert.Equal("Checking. Done.", string.Concat(events.OfType<TextDeltaEvent>().Select(e => e.Text)));
        Assert.Equal(GenerationFinishReason.Stop, Assert.Single(events.OfType<GenerationCompletedEvent>()).Reason);
        Assert.Equal(2, provider.Requests.Count);

        var tool = Assert.Single(provider.Requests[0].GetProperty("tools").EnumerateArray());
        Assert.Equal("function", tool.GetProperty("type").GetString());
        var definition = tool.GetProperty("function");
        Assert.Equal("read_file", definition.GetProperty("name").GetString());
        Assert.Equal("path", definition.GetProperty("parameters").GetProperty("required")[0].GetString());

        var messages = provider.Requests[1].GetProperty("messages");
        Assert.Equal(4, messages.GetArrayLength());
        Assert.Equal("assistant", messages[1].GetProperty("role").GetString());
        Assert.Equal("Checking. ", messages[1].GetProperty("content").GetString());
        var calls = messages[1].GetProperty("tool_calls");
        Assert.Equal(2, calls.GetArrayLength());
        AssertCall(calls[0], "call_inside", "notes.txt");
        AssertCall(calls[1], "call_outside", "../outside.txt");
        Assert.Equal("opaque compatibility signature", calls[0].GetProperty("extra_content")
            .GetProperty("google").GetProperty("thought_signature").GetString());
        Assert.False(calls[1].TryGetProperty("extra_content", out _));

        var allowed = ReadResult(messages[2], "call_inside");
        Assert.True(allowed.GetProperty("success").GetBoolean());
        Assert.Equal(NumberedWorkspaceNotes, allowed.GetProperty("content").GetString());

        var denied = ReadResult(messages[3], "call_outside");
        Assert.False(denied.GetProperty("success").GetBoolean());
        Assert.Equal("access_denied", denied.GetProperty("errorCode").GetString());
        Assert.DoesNotContain("outside file contents", provider.Requests[1].GetRawText());
    }

    [Theory]
    [InlineData(ProviderType.ChatGPT)]
    [InlineData(ProviderType.Gemini)]
    public async Task ProviderToolContinuation_ReplaysMetadataAndOnlyAllowedFileContents(ProviderType type)
    {
        if (!OperatingSystem.IsWindows())
            return;

        string workspace = OpenWorkspace();
        File.WriteAllText(Path.Combine(workspace, "notes.txt"), "workspace notes");
        File.WriteAllText(Path.Combine(_root, "outside.txt"), "outside file contents");

        string calls = type == ProviderType.ChatGPT ? ResponsesCalls : GeminiCalls;
        using var provider = new StreamingProvider(calls, FinalAnswer(type)) { Type = type };
        using var http = new HttpClient(provider);

        var events = await SendAsync(http, toolsEnabled: true, type: type);

        Assert.Equal("Checking. Done.", string.Concat(events.OfType<TextDeltaEvent>().Select(e => e.Text)));
        Assert.Equal(GenerationFinishReason.Stop, Assert.Single(events.OfType<GenerationCompletedEvent>()).Reason);
        Assert.Equal(2, provider.Requests.Count);
        var initial = provider.Requests[0];
        var continuation = provider.Requests[1];
        var tool = Assert.Single(initial.GetProperty("tools").EnumerateArray());
        Assert.DoesNotContain("outside file contents", continuation.GetRawText());

        JsonElement allowed;
        JsonElement denied;
        if (type == ProviderType.ChatGPT)
        {
            Assert.Equal("read_file", tool.GetProperty("name").GetString());
            Assert.Equal("reasoning.encrypted_content", initial.GetProperty("include")[0].GetString());
            Assert.False(continuation.GetProperty("store").GetBoolean());
            Assert.False(continuation.TryGetProperty("previous_response_id", out _));
            var input = continuation.GetProperty("input");
            Assert.Equal("opaque reasoning", input[1].GetProperty("encrypted_content").GetString());
            Assert.Equal("Checking. ", input[2].GetProperty("content")[0].GetProperty("text").GetString());
            Assert.Equal("item_inside", input[3].GetProperty("id").GetString());
            Assert.Equal("call_outside", input[4].GetProperty("call_id").GetString());
            allowed = ReadResponsesResult(input[5], "call_inside");
            denied = ReadResponsesResult(input[6], "call_outside");
        }
        else
        {
            var declaration = Assert.Single(tool.GetProperty("functionDeclarations").EnumerateArray());
            Assert.Equal("read_file", declaration.GetProperty("name").GetString());
            Assert.Equal("path", declaration.GetProperty("parametersJsonSchema").GetProperty("required")[0].GetString());
            var contents = continuation.GetProperty("contents");
            Assert.Equal("model", contents[1].GetProperty("role").GetString());
            var parts = contents[1].GetProperty("parts");
            Assert.Equal("opaque text signature", parts[0].GetProperty("thoughtSignature").GetString());
            Assert.Equal("opaque call signature", parts[1].GetProperty("thoughtSignature").GetString());
            Assert.Equal("call_inside", parts[1].GetProperty("functionCall").GetProperty("id").GetString());
            Assert.False(parts[2].TryGetProperty("thoughtSignature", out _));
            Assert.Equal("user", contents[2].GetProperty("role").GetString());
            var results = contents[2].GetProperty("parts");
            var first = results[0].GetProperty("functionResponse");
            var second = results[1].GetProperty("functionResponse");
            Assert.Equal("read_file", first.GetProperty("name").GetString());
            Assert.Equal("call_inside", first.GetProperty("id").GetString());
            Assert.False(second.TryGetProperty("id", out _));
            allowed = first.GetProperty("response");
            denied = second.GetProperty("response");
        }

        Assert.True(allowed.GetProperty("success").GetBoolean());
        Assert.Equal(NumberedWorkspaceNotes, allowed.GetProperty("content").GetString());
        Assert.False(denied.GetProperty("success").GetBoolean());
        Assert.Equal("access_denied", denied.GetProperty("errorCode").GetString());
    }

    [Theory]
    [InlineData(ProviderType.ChatGPT, false)]
    [InlineData(ProviderType.ChatGPT, true)]
    [InlineData(ProviderType.Gemini, false)]
    [InlineData(ProviderType.Gemini, true)]
    public async Task ProviderWithoutAllGates_DoesNotSendToolsOrContinue(ProviderType type, bool toolsEnabled)
    {
        if (!toolsEnabled && OperatingSystem.IsWindows())
            OpenWorkspace();

        using var provider = new StreamingProvider(type == ProviderType.ChatGPT ? ResponsesCalls : GeminiCalls) { Type = type };
        using var http = new HttpClient(provider);

        var events = await SendAsync(http, toolsEnabled, type: type);

        Assert.False(Assert.Single(provider.Requests).TryGetProperty("tools", out _));
        Assert.Equal(GenerationFinishReason.ToolCall, Assert.Single(events.OfType<GenerationCompletedEvent>()).Reason);
    }

    [Theory]
    [InlineData(ProviderType.ChatGPT)]
    [InlineData(ProviderType.Gemini)]
    public async Task IncompleteToolTurn_DoesNotDispatch(ProviderType type)
    {
        if (!OperatingSystem.IsWindows())
            return;

        OpenWorkspace();
        string stream = type == ProviderType.ChatGPT
            ? ResponsesCalls.Replace("response.completed", "response.incomplete").Replace(
                "\"output\":", "\"incomplete_details\":{\"reason\":\"max_output_tokens\"},\"output\":")
            : GeminiCalls.Replace("\"STOP\"", "\"MAX_TOKENS\"");
        using var provider = new StreamingProvider(stream) { Type = type };
        using var http = new HttpClient(provider);

        var events = await SendAsync(http, toolsEnabled: true, type: type);

        Assert.True(Assert.Single(provider.Requests).TryGetProperty("tools", out _));
        Assert.Equal(GenerationFinishReason.Length, Assert.Single(events.OfType<GenerationCompletedEvent>()).Reason);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    public async Task OrdinaryChat_OmitsToolsWhenAGateIsMissing(
        bool toolsEnabled, bool openWorkspace, bool registerTool)
    {
        if (openWorkspace && !OperatingSystem.IsWindows())
            return;
        if (openWorkspace)
            OpenWorkspace();

        using var provider = new StreamingProvider(Answer);
        using var http = new HttpClient(provider);

        var events = await SendAsync(http, toolsEnabled, registerTool);

        var request = Assert.Single(provider.Requests);
        Assert.False(request.TryGetProperty("tools", out _));
        Assert.Equal("Done.", Assert.Single(events.OfType<TextDeltaEvent>()).Text);
        Assert.Equal(GenerationFinishReason.Stop, Assert.Single(events.OfType<GenerationCompletedEvent>()).Reason);
    }

    private static readonly string NumberedWorkspaceNotes =
        $"Total lines: 1{Environment.NewLine}{Environment.NewLine}1 | workspace notes{Environment.NewLine}";

    private static readonly string Answer = Sse(
        """{"choices":[{"delta":{"content":"Done."},"finish_reason":"stop"}]}""");

    private static readonly string ResponsesCalls = Sse(
        """{"type":"response.output_text.delta","delta":"Checking. "}""",
        """{"type":"response.function_call_arguments.delta","delta":"{\"path\":\"notes"}""",
        """{"type":"response.completed","response":{"output":[{"type":"reasoning","id":"rs_1","encrypted_content":"opaque reasoning"},{"type":"message","role":"assistant","content":[{"type":"output_text","text":"Checking. "}]},{"type":"function_call","id":"item_inside","call_id":"call_inside","status":"completed","name":"read_file","arguments":"{\"path\":\"notes.txt\"}"},{"type":"function_call","id":"item_outside","call_id":"call_outside","name":"read_file","arguments":"{\"path\":\"../outside.txt\"}"}]}}""");

    private static readonly string GeminiCalls = Events(
        """{"candidates":[{"content":{"role":"model","parts":[{"text":"Checking. ","thoughtSignature":"opaque text signature"}]}}]}""",
        """{"candidates":[{"content":{"role":"model","parts":[{"functionCall":{"name":"read_file","id":"call_inside","args":{"path":"notes.txt"}},"thoughtSignature":"opaque call signature"}]}}]}""",
        """{"candidates":[{"content":{"role":"model","parts":[{"functionCall":{"name":"read_file","args":{"path":"../outside.txt"}}}]},"finishReason":"STOP"}]}""");

    private static string FinalAnswer(ProviderType type) => type == ProviderType.ChatGPT
        ? Sse("""{"type":"response.output_text.delta","delta":"Done."}""",
            """{"type":"response.completed","response":{"output":[]}}""")
        : Events("""{"candidates":[{"content":{"role":"model","parts":[{"text":"Done."}]},"finishReason":"STOP"}]}""");

    private static JsonElement ReadResponsesResult(JsonElement item, string id)
    {
        Assert.Equal("function_call_output", item.GetProperty("type").GetString());
        Assert.Equal(id, item.GetProperty("call_id").GetString());
        using var result = JsonDocument.Parse(item.GetProperty("output").GetString()!);
        return result.RootElement.Clone();
    }

    private static string Sse(params string[] chunks) => Events(chunks) + "data: [DONE]\n\n";

    private static string Events(params string[] chunks) =>
        string.Concat(chunks.Select(chunk => $"data: {chunk}\n\n"));

    private string OpenWorkspace()
    {
        string path = Directory.CreateDirectory(Path.Combine(_root, "workspace")).FullName;
        var workspace = _workspaces.RegisterWorkspace("Chat test workspace", path);
        _workspaceId = workspace.Id;
        _workspaces.OpenWorkspace(workspace.Id);
        return path;
    }

    [Fact]
    public async Task ChatDoesNotOfferToolsWhenActiveWorkspaceDiffersFromSessionBinding()
    {
        OpenWorkspace();
        using var provider = new StreamingProvider(Answer);
        using var http = new HttpClient(provider);

        await SendAsync(http, toolsEnabled: true, workspaceOverride: Guid.NewGuid());

        Assert.False(Assert.Single(provider.Requests).TryGetProperty("tools", out _));
    }

    private async Task<List<LlmEvent>> SendAsync(HttpClient http, bool toolsEnabled, bool registerTool = true,
        ProviderType type = ProviderType.OpenAICompatible, SLLM.Core.Tools.Interfaces.ITool? additionalTool = null,
        Action<ExecutionEvent>? observeExecution = null, Guid? workspaceOverride = null, EditFileTool? editTool = null)
    {
        var settings = new JsonFileStore<AppSettings>(Path.Combine(_root, "settings.json"));
        settings.Save(new AppSettings());
        var providers = new JsonFileStore<ProvidersOptions>(Path.Combine(_root, "providers.json"));
        providers.Save(new ProvidersOptions());
        var providerManager = new ProviderManager(providers, new ProviderTemplateService());
        providerManager.AddProvider("test", "test", new ProviderOptions
        {
            Type = type,
            CredentialId = type == ProviderType.OpenAICompatible ? null : "test-credential",
            BaseUrl = "https://provider.example/v1",
            Models = { ["model"] = new() { Capabilities = new() { Tools = toolsEnabled } } }
        });

        var credentials = new MemoryCredentialStore();
        var tokens = new OpenAiTokenStore(credentials);
        if (type == ProviderType.Gemini)
            credentials.Set("test-credential", "test-key");
        else if (type == ProviderType.ChatGPT)
            tokens.Save("test-credential", new OpenAiAuthSession
            {
                ClientId = "test-client", Subject = "test-user", AccessToken = "test-token",
                RefreshToken = "test-refresh", IdToken = "test-id", ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
                Scopes = ["chatgpt.tokens.use.direct"]
            });
        var auth = new OpenAiAuthService(http, settings, new OpenAiTokenValidator(http), tokens);
        var models = new ModelManager(providerManager, new LlmClientFactory(http, auth), credentials, settings);
        models.SelectModel("test", "model");

        var dbOptions = new DbContextOptionsBuilder<SllmDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_root, "chat.db")};Pooling=False")
            .Options;
        var factory = new TestDbFactory(dbOptions);
        using (var db = factory.CreateDbContext())
            db.Initialize();
        var sessions = new SessionManager(factory);
        var tools = new List<SLLM.Core.Tools.Interfaces.ITool>();
        if (registerTool) tools.Add(new ReadFileTool(_workspaces, _fileSystem));
        if (additionalTool != null) tools.Add(additionalTool);
        if (editTool != null) tools.Add(editTool);
        var registry = new ToolRegistry(tools);
        var chat = new ChatService(models, sessions, _workspaces, registry, new ToolExecutor(registry));

        var events = new List<LlmEvent>();
        Guid sessionId = sessions.CreateSession(workspaceId: workspaceOverride ?? _workspaceId).Id;
        await foreach (var item in chat.SendMessageAsync(sessionId, "Help with this workspace.", observeExecution: observeExecution))
            events.Add(item);

        // Raw tool results belong only to the current provider continuation.
        Assert.Equal(2, sessions.GetMessages(sessionId).Count);
        return events;
    }

    private static void AssertCall(JsonElement call, string id, string path)
    {
        Assert.Equal(id, call.GetProperty("id").GetString());
        Assert.Equal("function", call.GetProperty("type").GetString());
        var function = call.GetProperty("function");
        Assert.Equal("read_file", function.GetProperty("name").GetString());
        using var arguments = JsonDocument.Parse(function.GetProperty("arguments").GetString()!);
        Assert.Equal(path, arguments.RootElement.GetProperty("path").GetString());
    }

    private static JsonElement ReadResult(JsonElement message, string id)
    {
        Assert.Equal("tool", message.GetProperty("role").GetString());
        Assert.Equal(id, message.GetProperty("tool_call_id").GetString());
        using var result = JsonDocument.Parse(message.GetProperty("content").GetString()!);
        return result.RootElement.Clone();
    }

    public void Dispose()
    {
        if (_workspaceId is Guid id)
            _workspaces.UnregisterWorkspace(id);
        Directory.Delete(_root, recursive: true);
    }

    private sealed class TestDbFactory(DbContextOptions<SllmDbContext> options) : IDbContextFactory<SllmDbContext>
    {
        public SllmDbContext CreateDbContext() => new(options);
    }

    private sealed class StreamingProvider(params string[] responses) : HttpMessageHandler
    {
        public ProviderType Type { get; init; } = ProviderType.OpenAICompatible;
        public List<JsonElement> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(Type switch
            {
                ProviderType.ChatGPT => "/v1/responses",
                ProviderType.Gemini => "/v1/models/model:streamGenerateContent",
                _ => "/v1/chat/completions"
            }, request.RequestUri!.AbsolutePath);
            if (Type == ProviderType.ChatGPT)
                Assert.Equal("Bearer test-token", request.Headers.Authorization?.ToString());
            else if (Type == ProviderType.Gemini)
            {
                Assert.Equal("?alt=sse", request.RequestUri.Query);
                Assert.Equal("test-key", Assert.Single(request.Headers.GetValues("x-goog-api-key")));
            }
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            Requests.Add(json.RootElement.Clone());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responses[Requests.Count - 1], Encoding.UTF8, "text/event-stream")
            };
        }
    }
}