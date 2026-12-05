![Version](https://img.shields.io/badge/version-0.2.0-orange)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![C#](https://img.shields.io/badge/C%23-14-239120)
[![License](https://img.shields.io/badge/License-AGPL--3.0-blue)](LICENSE)
# SLLM — Lightweight LLM Harness

SLLM is a lightweight, modular, and extensible LLM harness built with C# and .NET 10.

The project aims to provide a unified interface for cloud-based and locally hosted language models while maintaining full control over conversation history, configuration, credentials, and agent behavior.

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
- Type-safe JSON configuration.
- Embedded provider templates.
- Template-driven provider configuration.
- Credentials stored separately from configuration files.
- Modular command system.
- Dependency injection.
- No third-party AI frameworks.

## Provider Support

| Provider | Status |
|---|---|
| Google Gemini | Implemented |
| OpenAI | Planned |
| OpenAI Codex | Planned |
| Anthropic | Planned |
| OpenRouter | Template available |
| DeepSeek | Template available |
| Groq | Template available |
| Mistral AI | Template available |
| xAI | Template available |
| Alibaba Qwen | Template available |
| llama.cpp | Template available |
| Ollama | Template available |
| LM Studio | Template available |
| vLLM | Template available |
| OpenAI-compatible servers | Planned |

Provider templates are available for 15 integrations. Additional client implementations are required to enable providers other than Gemini.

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
| ModelManager | Active model and client management |
| LlmClientFactory | Dynamic LLM client creation |
| ProviderTemplateService | Embedded provider template discovery and loading |
| ProviderConfigurationStore | JSON configuration persistence |
| ICredentialStore | Credential storage abstraction |
| ILlmClient | Provider-independent LLM client contract |

## Getting Started

### Requirements

- .NET 10 SDK
- An API key for a supported cloud provider

### Build

```bash
dotnet restore
dotnet build
```

### Run

```bash
dotnet run --project SLLM.Cli
```

### Configure a Provider

```text
You: /provider templates
You: /provider add gemini
API key: ***************
Provider 'gemini' added.

You: /models

gemini:
    gemini-4-hydrogen
    gemini-3.5-flash-lite

You: /model gemini gemini-3.5-flash-lite
Active model: gemini-3.5-flash-lite

You: Hello!
Assistant: Hello! How can I help you today?
```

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
| `/models` | List available models |
| `/model` | Display the active model |
| `/model <providerId> <modelId>` | Select an active model |

## Configuration

Application data is stored in the operating system's local application data directory.

On Windows:

```text
%LOCALAPPDATA%/SLLM/
├── providers.json
└── session.db
```

The provider configuration contains connection settings, model identifiers, capabilities, and credential references.

Provider templates define default configuration values, authentication requirements, and editable fields used by the user interface.

Templates are embedded into the core assembly and discovered automatically.

Users retain full control over their configuration and can modify JSON files manually.

## Credential Management

API keys and authentication tokens are never intentionally stored in provider configuration files.

SLLM uses a dedicated credential storage abstraction to keep authentication data separate from application configuration.

The current implementation stores credentials in memory only. Credentials must be entered again after restarting the application.

Persistent operating system-backed credential storage is planned.

## Design Principles

- **Provider independence** — avoid unnecessary dependency on a single model provider.
- **Simplicity** — prefer readable and maintainable solutions over excessive abstraction.
- **User control** — keep configuration transparent and editable.
- **Security by design** — separate credentials from application configuration.
- **Extensibility** — support new providers and interfaces without rewriting core functionality.
- **Local-first** — keep conversation history and application configuration under the user's control.
- **Minimal dependencies** — prefer standard .NET capabilities over heavyweight frameworks.

## Technology Stack

- C#
- .NET 10
- Entity Framework Core
- SQLite
- Microsoft.Extensions.DependencyInjection
- Microsoft.Extensions.Configuration
- System.Text.Json
- HttpClient
- System.Net.ServerSentEvents

## Roadmap

### Infrastructure

- [x] Modular core architecture
- [x] Command-line interface
- [x] Persistent conversation history
- [x] Streaming and cancellation
- [x] Gemini API integration
- [x] Provider templates
- [x] Dynamic provider management
- [x] Dynamic model selection
- [x] Persistent secure credential storage
- [x] Persistent application settings
- [ ] Provider error handling and retry policies
- [ ] Automated tests

### Model Integration

- [ ] OpenAI-compatible client
- [ ] Local inference server integration
- [ ] OpenAI Responses API
- [ ] Anthropic API
- [ ] ChatGPT authentication
- [ ] Codex integration
- [ ] Automatic model discovery
- [ ] Configurable reasoning effort
- [ ] Token usage statistics
- [ ] Time to first token and generation speed metrics

### Agent Capabilities

- [ ] System prompts
- [ ] Generation presets
- [ ] Tool calling
- [ ] Agent execution loop
- [ ] Permission management
- [ ] Hooks and event interception
- [ ] Skills
- [ ] Context management
- [ ] Retrieval-augmented generation (RAG)
- [ ] Model Context Protocol (MCP)
- [ ] Multimodal input
- [ ] Desktop interface

## Project Status

**Early development — v0.2.1**

SLLM currently provides a working persistent conversational interface, dynamic provider configuration, and model selection through the Gemini API.

The long-term goal is to build a lightweight, general-purpose LLM harness capable of running both local and cloud-based models without sacrificing user control, transparency, or maintainability.

---

**Built for developers who want to control their AI tools, not the other way around.**

## License

SLLM is licensed under the GNU Affero General
Public License v3.0 (AGPL-3.0-only).

See the [LICENSE](LICENSE) file for details.