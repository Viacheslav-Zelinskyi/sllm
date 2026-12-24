![Version](https://img.shields.io/badge/version-0.3.0-orange)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![C#](https://img.shields.io/badge/C%23-14-239120)
[![License](https://img.shields.io/badge/License-AGPL--3.0-blue)](LICENSE)

# SLLM

**A lightweight, security-first, provider-independent LLM harness built with C# and .NET.**

SLLM is designed around a simple principle: language models are untrusted by default. They should not receive unrestricted access to the user's filesystem, credentials, processes, or network merely because they can generate tool calls.

Instead of adding security as an optional layer after agent capabilities are implemented, SLLM is building the execution boundaries first.

The goal is a practical, transparent harness for local and cloud models that gives users control over their data, tools, and execution permissions without relying on a heavyweight AI framework.

> Model intelligence is not a security boundary. Permissions must be enforced outside the model.

## Security by Design

SLLM follows a defense-in-depth approach. Credentials, filesystem operations, process execution, workspace lifecycle, and dependency management are treated as separate security concerns.

The harness is intended to remain in control even when a model, tool response, or third-party instruction is untrusted. Security decisions belong to the host and operating system, not to the model's system prompt.

### Credential isolation

- API keys and OAuth tokens are stored separately from JSON configuration.
- Windows uses Windows Credential Manager; Linux uses Secret Service through libsecret.
- Provider configuration contains credential references instead of plaintext tokens.
- ChatGPT authorization uses OAuth with PKCE, callback state validation, ID token validation, and persistent session storage.
- Unsupported platforms currently have a non-persistent, in-memory credential backend.

OS-backed credential storage reduces the exposure of secrets through configuration files. It does not protect against every process running with the same user privileges. Agent isolation is therefore an independent requirement.

### Workspace boundaries

Filesystem access is designed around explicitly selected workspaces rather than unrestricted access to the user's home directory.

- Persistent project and temporary workspaces.
- Path traversal and workspace boundary validation.
- Symbolic link, junction, and reparse point handling.
- Handle-based filesystem operations to reduce TOCTOU risks.
- Cross-process workspace leases.
- Safe temporary workspace cleanup and abandoned workspace recovery.
- Unregistering a project preserves its files.

These controls are implemented and tested independently of the model. Filesystem helpers are not treated as a substitute for OS-level process isolation.

### OS-backed execution isolation

The Windows sandbox foundation uses native Windows mechanisms:

- Dedicated AppContainer identities.
- Restricted workspace ACLs and low mandatory integrity labels.
- Job Objects for process containment and lifecycle management.
- Suspended worker initialization with the expected container identity and job membership verified before execution.
- An explicitly constructed child environment without inherited host handles in the test launcher.

Real isolated .NET worker processes are used to test access to synthetic files inside and outside the workspace, including access across container identities and through junctions.

| Security control | Current status |
|---|---|
| Workspace boundary and safe cleanup | Implemented and tested |
| Cross-process workspace leases and recovery | Implemented and tested |
| Windows AppContainer and Job Object foundations | Implemented and tested |
| Workspace file read, write, and delete | Integration tested |
| Protected external file access denial | Integration tested |
| Cross-container file access denial | Integration tested |
| Junction access to another protected workspace | Integration tested |
| Host environment sentinel isolation | Integration tested |
| TCP loopback access | Behavioral isolation test passed |
| Complete network isolation | Verification pending |
| Descendant process containment and resource limits | In development |
| Production sandbox-backed tool execution | Planned |
| Linux execution sandbox | Planned |

The Windows sandbox is currently an execution foundation, not a production-ready agent sandbox. A failed loopback connection can reflect either an explicit denial or a timeout; it does not prove complete network isolation. Standard AppContainer processes may also access resources granted to broader application groups.

### Explicit execution permissions

SLLM's planned agent architecture separates conversational capabilities from execution capabilities.

| Mode | Intended permissions |
|---|---|
| Chat | Conversation without direct filesystem or process execution |
| Project Agent | Work within an explicitly registered project |
| Temporary Agent | Task-scoped workspace with controlled tools and cleanup |
| System Agent | Future opt-in system automation with explicit approvals by default |

Workspace management is implemented; the agent execution loop and runtime approval policy are not yet integrated.

External MCP servers and already-running applications are separate trust boundaries. Connecting to an MCP server does not automatically make that server sandboxed. SLLM plans to distinguish isolated local execution from external capabilities that require explicit trust and authorization.

### Dependency and supply-chain security

SLLM avoids third-party AI frameworks and favors native .NET and operating-system facilities wherever practical.

The solution enables:

- NuGet vulnerability auditing for direct and transitive dependencies.
- Reporting of low and higher severity advisories.
- Build errors for high and critical vulnerability warnings.
- Package lock files and locked dependency restoration.

These controls reduce supply-chain risk; they cannot eliminate it. Failed advisory-feed requests must not be interpreted as evidence that dependencies are safe.

## Features

- Interactive CLI with streaming responses, Markdown rendering, reasoning summaries, and cancellation via Ctrl+C.
- Persistent conversation history, session restoration, and preservation of interrupted responses.
- Dynamic provider management, model switching, and persistent model selection.
- Native Gemini integration, OpenAI-compatible streaming, and ChatGPT subscription authentication.
- Typed generation events, configurable reasoning effort, and persistent per-model options.
- Token usage, cached and reasoning tokens, TTFT, TTFA, total latency, and output-rate metrics when supported by the provider.
- Embedded provider templates and editable, typed JSON configuration.
- Secure credential storage and workspace management.

Reasoning summaries are provider-supplied and may be unavailable even when reasoning tokens are reported. Generation timings are client-observed, not direct measurements of internal model prefill or token generation.

## Provider Support

| Provider | Status |
|---|---|
| Google Gemini | Implemented and tested |
| ChatGPT subscription | Implemented and tested via Responses API |
| OpenAI-compatible Chat Completions | Implemented; tested against a mock SSE server |
| OpenRouter, DeepSeek, Groq, Mistral, xAI, Qwen | Templates available; live verification pending |
| llama.cpp, Ollama, LM Studio, vLLM | Templates available; live verification pending |
| OpenAI API key, Codex, Anthropic | Planned |

Compatible servers can use the shared Chat Completions client, subject to their API behavior. Live local inference has not yet been verified.

ChatGPT subscription authorization is subject to account eligibility, available models, and usage limits. Model discovery and catalog persistence are implemented; automatic catalog synchronization during provider setup remains pending.

## Getting Started

### Requirements

- .NET 10 SDK
- A supported inference source: Gemini API key, eligible ChatGPT account, or compatible server
- Browser for ChatGPT authorization
- For persistent credentials on Linux: libsecret and a compatible Secret Service provider

Windows credential storage has been verified. Linux credential storage is implemented but awaits end-to-end verification.

### Build and run

```bash
dotnet restore --locked-mode
dotnet build --no-restore
dotnet run --project SLLM.Cli
```

### Configure a provider

Google Gemini:

```text
You: /provider add gemini
API key: ***************
Provider 'gemini' added.

You: /models
You: /model gemini gemini-3.5-flash-lite
```

ChatGPT subscription:

```text
You: /provider add openai-chatgpt chatgpt
Opening ChatGPT authorization...
ChatGPT authorization successful.
Provider 'chatgpt' added.
```

Authorize in your browser. Once the model catalog has been populated, select an available model through `/models` and `/model`.

OpenAI-compatible server:

```text
You: /provider add openai-compatible local
Name [OpenAI Compatible]: Local Inference
Base URL [http://127.0.0.1:8080/v1/]:
Model ID to add, Enter to finish []: your-model-id
Model ID to add, Enter to finish []:
API key:

You: /model local your-model-id
```

Use your server's actual endpoint and model identifier. Provide an API key only when required.

### CLI commands

| Command | Purpose |
|---|---|
| `/help` | Show available commands |
| `/clear`, `/exit` | Clear terminal or exit |
| `/new`, `/sessions` | Create or list sessions |
| `/resume <id>` | Restore a session |
| `/rename <title>`, `/delete <id>` | Manage sessions |
| `/providers`, `/provider templates` | List providers or templates |
| `/provider add <templateId> [providerId]` | Add provider |
| `/provider edit <providerId>` | Edit provider |
| `/provider remove <providerId>` | Remove provider |
| `/models`, `/model` | List models or display active model |
| `/model <providerId> <modelId>` | Select model |
| `/effort`, `/effort <level>` | Inspect or set model reasoning effort |
| `/workspace add` | Register a project workspace |

Use `/help` for the current build's complete command list.

### Reading workspace files in chat

On Windows, chat can offer `read_file` to the selected model when an active workspace is open, the built-in tool is registered, and the model is configured with `"Capabilities": { "Tools": true }` in its `providers.json` model entry. Use `/workspace open <id>` to activate a registered workspace or `/workspace close` to stop offering the tool on subsequent turns.

Supported provider types are `ChatGPT` (account sign-in through Responses), `Gemini` (Google API key through native GenerateContent), and `OpenAICompatible` (streamed Chat Completions). To use Gemini's OpenAI-compatible endpoint instead of the native provider, set the `OpenAICompatible` base URL to `https://generativelanguage.googleapis.com/v1beta/openai/` and configure a Gemini API key. The selected model and endpoint must support function calling.

The tool accepts relative paths and reads UTF-8 text files up to 64 KiB through the existing workspace access checks. The model can request a read without a separate confirmation. **Successful reads send file contents to the configured provider** as part of the current chat turn. Only enable this capability with a provider and workspace whose contents you are willing to share.

## Architecture

The core is independent of the CLI and designed for reuse by future interfaces. Provider adapters translate model-specific protocols into a shared event contract. Execution security belongs to the core, not the presentation layer.

```text
SLLM/
├── SLLM.Cli/                 Interactive terminal
├── SLLM.Core/                Providers, storage, workspaces, security
├── SLLM.Security.Tests/      Security regression and integration tests
├── SLLM.Security.TestWorker/ External process test fixture
├── Directory.Build.props     Shared dependency security policy
└── SLLM.slnx
```

Built with C# 14, .NET 10, EF Core, SQLite, System.Text.Json, HttpClient, SSE, dependency injection, native OS APIs, and xUnit.

### Local data

On Windows, SLLM uses:

```text
%LOCALAPPDATA%/SLLM/
├── providers.json
├── settings.json
├── session.db
└── temp/
    └── workspaces/
```

Provider configuration, application settings, and conversation history remain locally managed and editable. Credentials are stored separately. Settings include the active model, installation identifier, and model-specific generation options.

## Testing

Security tests include real-process integration checks, not only unit tests of path validation and permission helpers.

| Latest reported run | Passed | Failed |
|---|---:|---:|
| Full suite before the latest isolation expansion | 142 | 0 |
| Windows sandbox isolation suite | 11 | 0 |

The expected current full suite size is 147 tests; a fresh full-suite run is needed to confirm that count. Platform capabilities and prerequisites affect test coverage.

```powershell
dotnet restore --locked-mode
dotnet list package --include-transitive --vulnerable
dotnet build --no-restore
dotnet test --no-build --no-restore
```

Focused isolation tests:

```powershell
dotnet test --no-restore --filter FullyQualifiedName~WindowsSandboxIsolationTests
```

## Roadmap

### Execution and security

- [x] OS-backed credential storage (Windows verified)
- [x] Workspace boundaries, temporary workspace lifecycle, leases, and recovery
- [x] Windows AppContainer and Job Object foundations
- [x] Real-process filesystem and cross-container isolation tests
- [x] Dependency auditing and package lock files
- [ ] Descendant process isolation and resource limits
- [ ] Comprehensive network isolation verification
- [ ] Production Windows sandbox executor
- [ ] Linux sandbox and credential integration verification
- [ ] Runtime permissions, approval flows, and security audit logging
- [ ] Crash-safe OAuth credential updates, refresh verification, and revocation

### Models and agent capabilities

- [x] Gemini, ChatGPT subscription, and OpenAI-compatible streaming
- [x] Typed generation events, reasoning effort, rendering, and metrics
- [ ] Additional providers, automatic model synchronization, and retry policies
- [ ] Tool calling and sandbox-backed agent execution loop
- [ ] Agent profiles, system prompts, skills, and hooks
- [ ] MCP integration with explicit trust boundaries
- [ ] Intelligent context management, persistent agent knowledge, and RAG
- [ ] Multimodal input and desktop interface
- [ ] Opt-in system automation

## Project Status

**Early development — v0.3.0**

SLLM currently provides a persistent conversational interface, multiple inference protocols, secure credential management, workspace infrastructure, and a tested Windows sandbox foundation.

The next development milestone is to harden process execution, complete sandbox integration, and implement the Linux backend before exposing general-purpose agent tools.

Security by design is an architectural commitment, not a claim that the current development build is free of vulnerabilities or safe for arbitrary untrusted code.

---

**Built for developers who want to control their AI tools, not the other way around.**

## License

SLLM is licensed under the GNU Affero General Public License v3.0 (AGPL-3.0-only).

See the [LICENSE](LICENSE) file for details.
