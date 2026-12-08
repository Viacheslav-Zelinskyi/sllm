![Version](https://img.shields.io/badge/version-0.3.0-orange)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![C#](https://img.shields.io/badge/C%23-14-239120)
[![License](https://img.shields.io/badge/License-AGPL--3.0-blue)](LICENSE)

# SLLM — Lightweight LLM Harness

SLLM is a lightweight, modular, and extensible LLM harness built with C# and .NET 10.

The project provides a unified interface for cloud-based and locally hosted language models while maintaining control over conversation history, configuration, credentials, and future agent behavior.

SLLM is designed with simplicity, transparency, performance, and provider independence in mind.

## Features

- Interactive command-line interface.
- Real-time response streaming via Server-Sent Events (SSE).
- Persistent conversation history using SQLite and Entity Framework Core.
- Session creation, renaming, deletion, and restoration.
- Automatic session title generation.
- Conversation context restoration across application restarts.
- Generation cancellation using Ctrl+C.
- Preservation of partially generated responses.
- Dynamic provider management and model selection.
- Persistent active model selection.
- Provider-independent conversation history and model switching.
- Type-safe JSON configuration and reusable JSON file storage.
- Embedded, template-driven provider configuration.
- Native Google Gemini API integration.
- OpenAI-compatible Chat Completions API integration.
- ChatGPT subscription authentication through Sign in with ChatGPT.
- OAuth authorization with PKCE, dynamic client registration, and ID token validation.
- Persistent OAuth sessions and automatic access token refresh implementation.
- ChatGPT model discovery and model catalog persistence.
- OpenAI Responses API streaming with ChatGPT subscription authorization.
- Operating system-backed credential storage.
- Modular command system and dependency injection.
- No third-party AI frameworks.

## Provider Support

| Provider | Status |
|---|---|
| Google Gemini | Implemented and tested |
| ChatGPT (subscription) | Implemented and tested via Responses API |
| OpenAI (API key) | Planned |
| OpenAI Codex | Planned |
| Anthropic | Planned |
| OpenAI-compatible servers | Implemented; verified against a mock server |
| OpenRouter | Template available; live integration pending verification |
| DeepSeek | Template available; live integration pending verification |
| Groq | Template available; live integration pending verification |
| Mistral AI | Template available; live integration pending verification |
| xAI | Template available; live integration pending verification |
| Alibaba Qwen | Template available; live integration pending verification |
| llama.cpp | Template available; live integration pending verification |
| Ollama | Template available; live integration pending verification |
| LM Studio | Template available; live integration pending verification |
| vLLM | Template available; live integration pending verification |

OpenAI-compatible providers can use the shared Chat Completions client when their configuration and API behavior are compatible. Individual provider compatibility and live local inference have not yet been verified.

ChatGPT subscription access uses OAuth authorization and is subject to account eligibility, available models, and subscription usage limits. It does not require a separate OpenAI API key.

## Architecture

SLLM separates application logic from presentation, allowing the same core functionality to be reused by different user interfaces.

```text
SLLM/
├── SLLM.Cli/
│   ├── Application/
│   ├── Commands/
│   ├── Extensions/
│   ├── Models/
│   └── Presentation/
├── SLLM.Core/
│   ├── Authentication/
│   │   └── OpenAI/
│   ├── Clients/
│   ├── Configuration/
│   │   ├── Defaults/
│   │   └── Templates/
│   │       └── Providers/
│   ├── Extensions/
│   ├── Factories/
│   ├── Interfaces/
│   ├── Models/
│   ├── Services/
│   └── Storage/
└── SLLM.slnx
```

### Core Components

| Component | Responsibility |
|---|---|
| ChatService | Conversation orchestration and response streaming |
| SessionManager | Persistent session and message management |
| ProviderManager | Provider configuration management |
| ModelManager | Active model and client management, persistent model selection |
| LlmClientFactory | Dynamic LLM client creation |
| ProviderTemplateService | Embedded provider template discovery and loading |
| JsonFileStore&lt;T&gt; | Reusable, type-safe JSON configuration persistence |
| ICredentialStore | Platform-independent credential storage contract |
| ILlmClient | Provider-independent LLM client contract |
| GeminiClient | Native Gemini API integration |
| OpenAiCompatibleClient | OpenAI-compatible Chat Completions streaming |
| OpenAiResponsesClient | Responses API streaming with ChatGPT authorization |
| Pkce | PKCE verifier and challenge generation |
| OAuthCallbackListener | Local OAuth callback handling |
| OpenAiAuthService | ChatGPT authorization, token exchange, and refresh |
| OpenAiTokenValidator | Cryptographic ID token and identity validation |
| OpenAiTokenStore | Persistent OAuth session storage |
| OpenAiModelService | ChatGPT model catalog discovery |

## Getting Started

### Requirements

- .NET 10 SDK.
- Windows or Linux for persistent OS-backed credential storage.
- At least one supported inference source: a Gemini API key, an eligible ChatGPT account, or an OpenAI-compatible server.
- A web browser for ChatGPT authorization.
- On Linux, libsecret and a compatible Secret Service provider for persistent credentials.

Windows credential storage has been verified. Linux credential storage is implemented but has not yet been verified in an end-to-end test.

### Build

```bash
dotnet restore
dotnet build
```

### Run

```bash
dotnet run --project SLLM.Cli
```

### Configure Google Gemini

```text
You: /provider add gemini
API key: ***************
Provider 'gemini' added.

You: /models
You: /model gemini gemini-3.5-flash-lite
Active model: gemini-3.5-flash-lite

You: Hello!
Assistant: Hello! How can I help you today?
```

### Configure ChatGPT

```text
You: /provider add openai-chatgpt chatgpt
Opening ChatGPT authorization...
ChatGPT authorization successful.
Provider 'chatgpt' added.
```

Sign in through the browser and grant SLLM permission to use your ChatGPT subscription limits.

The model discovery service retrieves and stores the available model catalog. In the current development version, catalog retrieval has been tested through an explicit initialization call; automatic synchronization during provider setup and a dedicated refresh command are still pending.

Once the catalog has been populated:

```text
You: /models
You: /model chatgpt gpt-6.2-sol
Active model: gpt-6.2-sol

You: /new
Session created: New chat

You: Привіт! Напиши коротке привітання українською.
Assistant: Привіт! Бажаю тобі гарного дня й приємних несподіванок!
```

Model availability depends on the authenticated account and may change over time.

### Configure an OpenAI-Compatible Server

Start an inference server that exposes an OpenAI-compatible Chat Completions endpoint.

```text
You: /provider add openai-compatible local
Name [OpenAI Compatible]: Local Inference
Base URL [http://127.0.0.1:8080/v1/]:
Model ID to add, Enter to finish []: your-model-id
Model ID to add, Enter to finish []:
API key:
Provider 'local' added.

You: /model local your-model-id
```

Use the actual model identifier and base URL provided by your server. Supply an API key only if required. The shared client has been verified against a mock SSE server; live inference server testing remains pending.

## Available Commands

| Command | Description |
|---|---|
| `/help` | Display available commands |
| `/clear` | Clear the terminal |
| `/exit` | Exit the application |
| `/new` | Create a new session |
| `/sessions` | List saved sessions |
| `/resume <id>` | Restore an existing session |
| `/rename <title>` | Rename the active session |
| `/delete <id>` | Delete a session |
| `/providers` | List configured providers |
| `/provider templates` | List available provider templates |
| `/provider add <templateId> [providerId]` | Add a provider |
| `/provider edit <providerId>` | Edit a provider |
| `/provider remove <providerId>` | Remove a provider |
| `/models` | List configured models |
| `/model` | Display the active model |
| `/model <providerId> <modelId>` | Select an active model |

## Configuration

Application data is stored in the operating system's local application data directory.

On Windows:

```text
%LOCALAPPDATA%/SLLM/
├── providers.json
├── settings.json
└── session.db
```

### Provider Configuration

`providers.json` contains connection settings, model identifiers, capabilities, reasoning effort metadata, and credential references.

Provider templates define default configuration values, authentication requirements, and editable fields used by the user interface. Templates are embedded into the core assembly and discovered automatically.

### Application Settings

`settings.json` stores persistent application settings, including the installation identifier used by ChatGPT authorization and the last selected model.

```json
{
  "HostId": "urn:uuid:00000000-0000-0000-0000-000000000000",
  "LastSelectedModel": {
    "ProviderId": "chatgpt",
    "ModelId": "gpt-6.2-sol"
  }
}
```

The host identifier above is illustrative. SLLM generates its own identifier when needed.

Users retain control over their configuration and can modify JSON files manually. Configuration files are managed through a reusable typed JSON store with temporary-file replacement on save.

## Credential Management

API keys and authentication tokens are stored separately from provider and application configuration files.

SLLM uses a dedicated `ICredentialStore` abstraction with platform-specific implementations:

| Platform | Credential backend | Status |
|---|---|---|
| Windows | Windows Credential Manager | Implemented and verified |
| Linux | Secret Service via libsecret | Implemented; verification pending |
| Other platforms | In-memory fallback | Non-persistent |

ChatGPT OAuth access tokens, refresh tokens, ID tokens, and session metadata are stored as separate credential records. Configuration files contain only credential references.

ChatGPT authentication uses PKCE, callback state validation, cryptographic ID token validation, and scope validation. Access token refresh is implemented, but refresh rotation and expiration handling still require end-to-end testing.

Credential storage does not provide a sandbox against other processes running with the same user privileges. OAuth credential updates currently span multiple records, so crash-safe token rotation and cross-process synchronization remain future work. Removing a provider removes its associated local credentials; server-side OAuth revocation is not yet implemented.

## Design Principles

- **Provider independence** — avoid unnecessary dependency on a single model provider.
- **Simplicity** — prefer readable and maintainable solutions over excessive abstraction.
- **User control** — keep configuration transparent and editable.
- **Security by design** — separate credentials from application configuration and build toward explicit agent permissions.
- **Extensibility** — support new providers and interfaces without rewriting core functionality.
- **Local-first** — keep conversation history and application configuration under the user's control.
- **Minimal dependencies** — prefer standard .NET capabilities over heavyweight frameworks.

## Technology Stack

- C# 14
- .NET 10
- ASP.NET Core (standalone mock inference test server)
- Entity Framework Core
- SQLite
- Microsoft.Extensions.DependencyInjection
- System.Text.Json
- HttpClient
- HttpListener
- System.Net.ServerSentEvents
- Microsoft.IdentityModel.JsonWebTokens
- Microsoft.IdentityModel.Protocols.OpenIdConnect
- Windows Credential Manager (WinCred)
- libsecret / Secret Service
- OAuth 2.0, PKCE, and OpenID Connect

## Roadmap

### Infrastructure

- [x] Modular core architecture
- [x] Command-line interface
- [x] Persistent conversation history
- [x] Streaming and cancellation
- [x] Provider templates
- [x] Dynamic provider management
- [x] Dynamic model selection
- [x] Persistent secure credential storage (Windows verified)
- [x] Persistent application settings
- [x] Reusable typed JSON storage
- [ ] Linux credential storage verification
- [ ] Crash-safe credential updates and cross-process synchronization
- [ ] Provider error handling and retry policies
- [ ] Automated tests

### Model Integration

- [x] Gemini API integration
- [x] OpenAI-compatible client (mock server verified)
- [x] ChatGPT authentication with OAuth and PKCE
- [x] Dynamic OAuth client registration
- [x] ID token validation and persistent OAuth sessions
- [x] OpenAI Responses API with ChatGPT subscription authorization
- [x] ChatGPT model discovery and catalog persistence
- [x] Automatic access token refresh implementation
- [ ] End-to-end token refresh and rotation verification
- [ ] Reuse existing OAuth client registrations during reauthorization
- [ ] OAuth logout and server-side token revocation
- [ ] Automatic model catalog synchronization and refresh command
- [ ] Generalized model discovery for other providers
- [ ] Live local inference server integration testing
- [ ] OpenAI API key authentication
- [ ] Anthropic API
- [ ] Codex integration
- [ ] Typed generation events
- [ ] Configurable reasoning effort
- [ ] Token usage statistics
- [ ] Time to first token and generation speed metrics

### Agent Capabilities

- [ ] System prompts
- [ ] Generation presets
- [ ] Tool calling
- [ ] Permission management
- [ ] Agent execution loop
- [ ] Hooks and event interception
- [ ] Skills
- [ ] Context management
- [ ] Retrieval-augmented generation (RAG)
- [ ] Model Context Protocol (MCP)
- [ ] Multimodal input
- [ ] Desktop interface

## Project Status

**Early development — v0.3.0**

SLLM currently provides a working persistent conversational interface with native Gemini integration, an OpenAI-compatible streaming client verified against a mock server, and working ChatGPT subscription authentication and text generation through the Responses API.

Provider management, model selection, conversation storage, and credential handling are implemented. ChatGPT model discovery and secure credential persistence have been verified on Windows. Additional integration testing, OAuth lifecycle hardening, and provider error handling remain in progress.

The long-term goal is to build a lightweight, general-purpose LLM harness capable of running both local and cloud-based models without sacrificing user control, transparency, or maintainability.

---

**Built for developers who want to control their AI tools, not the other way around.**

## License

SLLM is licensed under the GNU Affero General Public License v3.0 (AGPL-3.0-only).

See the [LICENSE](LICENSE) file for details.
