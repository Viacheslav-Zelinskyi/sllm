![Version](https://img.shields.io/badge/version-0.3.0-orange)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![C#](https://img.shields.io/badge/C%23-14-239120)
[![License](https://img.shields.io/badge/License-AGPL--3.0-blue)](LICENSE)

# SLLM

**A lightweight, security-first, provider-independent LLM harness built with C# and .NET.**

![SLLM terminal chat showing a completed file creation tool call and the selected model, provider, and workspace](docs/images/sllm-tui.png)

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
| Windows descendant process containment, resource limits, and execution timeouts | Integration tested |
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

Chat already supports a limited set of built-in workspace file tools on Windows. General-purpose sandbox-backed agent execution and runtime approvals are not yet integrated.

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

- Interactive TUI with streaming Markdown, collapsible execution traces, and a plain CLI fallback.
- Persistent conversation history and per-session workspace selection, with preservation of interrupted responses.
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

ChatGPT subscription authorization is subject to account eligibility, available models, and usage limits. SLLM loads the account’s model catalog after sign-in and on the first opening of **Models & providers** each run. Use **Refresh ChatGPT models…** to retry or check for newly available models. Refresh adds new models without overwriting saved entries or changing the active model.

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

Interactive terminals open the TUI by default. **Enter** sends; use **Ctrl+J** for a newline. **Shift+Enter** and **Alt+Enter** also insert a newline when the terminal reports the modifier distinctly. Legacy terminals may send plain Enter for Shift+Enter; use Ctrl+J in that case. **Tab/Shift+Tab** navigate the transcript, composer, and selectors. **F1** opens Commands, **F2** Sessions, **F3** Models and providers, and **F4** Workspaces. Type to filter a picker, then use the arrow keys and **Enter** to select. **Page Up/Down** or the mouse wheel scroll the conversation; returning to the bottom resumes automatic following. **Esc** closes a dialog or cancels the current operation. **Ctrl+C** cancels active generation and is left to the control for copying when idle. **Ctrl+N** starts a new chat draft, and **Ctrl+Q** quits. Slash commands still work in the composer.

Use **F3** or the composer's model selector to open the same **Models and providers** menu. Choose **Add provider…** to pick a template, enter a unique provider ID, and complete the template's setup. The same menu lets you edit or remove existing providers.

Choose **Add model…** to register a model under an enabled provider. Enter the model ID used by that provider. The provider and model are saved and visible in the menu immediately and after restart. Adding either does not change the active model; select a `provider/model` entry to activate it.

In a new draft, choose a workspace before sending the first message. Use **F4** (or the composer’s **Workspace** selector) to open a registered workspace, browse for an existing folder, create a folder, or choose **No workspace**. A session saves its workspace selection and restores it on resume. Changing the workspace in an existing session updates that session only. Older sessions start unbound; if a saved workspace is no longer available, the session opens without it.

Assistant replies render Markdown independently of the inline execution trace, which collapses when the turn finishes. Click a trace or entry, or use **Up/Down** in the transcript to move between them and **F5** to expand or collapse. **F6** toggles the activity log. The trace shows model rounds, reported token counts, and actual tool outcomes and errors. Raw arguments, arbitrary result bodies, and thinking contents are withheld. For newly created text files, the redacted diff shows line counts, green additions, and a red `--- /dev/null` header; there are no deleted lines. No file is reopened to produce the preview. Recent traces are available when switching sessions in the same process; older sessions have no synthetic trace.

Use `dotnet run --project SLLM.Cli -- --plain` for the original line-oriented CLI. Redirected streams and unsupported terminals also use plain mode.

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
| `/new`, `/sessions` | Start a new chat draft or list saved sessions |
| `/resume <id>` | Restore a session |
| `/rename <title>`, `/delete <id>` | Manage sessions |
| `/providers`, `/provider templates` | List providers or templates |
| `/provider add <templateId> [providerId]` | Add provider |
| `/provider edit <providerId>` | Edit provider |
| `/provider refresh-models [providerId]` | Load newly available models for one or all enabled ChatGPT providers |
| `/provider model-tools <providerId> <modelId> <true\|false>` | Change only the saved tool setting for a model |
| `/provider remove <providerId>` | Remove provider |
| `/models`, `/model` | List models or display active model |
| `/model <providerId> <modelId>` | Select model |
| `/effort`, `/effort <level>` | Inspect or set model reasoning effort |
| `/workspace add`, `/workspace create` | Register an existing folder or create and register a new one |
| `/workspace open <id>`, `/workspace close` | Select or clear the workspace for the current chat |

Use `/help` for the current build's complete command list.

### Workspace file tools in chat

ChatGPT discovery enables tools for newly imported model IDs with documented Responses function calling. The account catalog does not document a function-calling flag, so unknown IDs default to tools off. Refresh never changes saved entries. To update an existing model, use `/provider model-tools <providerId> <modelId> true` (or `false` to disable), then reselect it if it is currently active or restart SLLM.

On Windows, chat can offer the built-in `read_file` and `create_file` tools when the active workspace matches the session's saved workspace and the model is configured with `"Capabilities": { "Tools": true }` in its `providers.json` model entry. Use `/workspace open <id>` to select a registered workspace or `/workspace close` to stop offering file tools on subsequent turns.

Supported provider types are `ChatGPT` (account sign-in through Responses), `Gemini` (Google API key through native GenerateContent), and `OpenAICompatible` (streamed Chat Completions). To use Gemini's OpenAI-compatible endpoint instead of the native provider, set the `OpenAICompatible` base URL to `https://generativelanguage.googleapis.com/v1beta/openai/` and configure a Gemini API key. The selected model and endpoint must support function calling.

`read_file` accepts relative paths and reads UTF-8 text files up to 64 KiB. `create_file` creates a new file without overwriting an existing one. Both use the workspace access checks and can run without separate confirmation. **Successful reads send file contents to the configured provider** as part of the current chat turn. Only enable this capability with a provider and workspace whose contents you are willing to share.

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

| Windows verification run | Passed | Failed |
|---|---:|---:|
| Full suite | 179 | 12 |
| Focused session workspace and chat file tool tests | 20 | 0 |

All 12 failures in the full run occurred because Windows denied symbolic-link creation. To run those tests, enable Windows Developer Mode or use an account with permission to create symbolic links.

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
- [x] Windows descendant containment, process and memory limits, CPU caps, execution timeouts, and shared output quotas
- [ ] Comprehensive network isolation verification
- [ ] Production Windows sandbox executor
- [ ] Linux sandbox and credential integration verification
- [ ] Runtime permissions, approval flows, and security audit logging
- [ ] Crash-safe OAuth credential updates, refresh verification, and revocation

### Models and agent capabilities

- [x] Gemini, ChatGPT subscription, and OpenAI-compatible streaming
- [x] Typed generation events, reasoning effort, rendering, and metrics
- [ ] Additional providers, automatic model synchronization, and retry policies
- [x] Provider tool calling with workspace-scoped `read_file` and `create_file` on Windows
- [ ] General-purpose sandbox-backed agent execution loop
- [ ] Agent profiles, system prompts, skills, and hooks
- [ ] MCP integration with explicit trust boundaries
- [ ] Intelligent context management, persistent agent knowledge, and RAG
- [ ] Multimodal input and desktop interface
- [ ] Opt-in system automation

### Terminal experience

- [x] Interactive TUI with model, provider, session, and workspace pickers; plain CLI fallback
- [x] Workspace selection before the first message and per-session restoration on resume
- [x] Expandable execution traces and color-coded, redacted file creation previews
- [ ] Verified before/after previews for file edits and deletions

## Project Status

**Early development — v0.3.0**

SLLM currently provides a terminal chat interface, persistent sessions with workspace selection, workspace-scoped file tools, multiple inference protocols, secure credential management, and a tested Windows sandbox foundation.

The next execution milestone is to integrate a production Windows sandbox executor and runtime approvals before exposing general-purpose agent tools. Linux execution isolation remains planned.

Security by design is an architectural commitment, not a claim that the current development build is free of vulnerabilities or safe for arbitrary untrusted code.

---

**Built for developers who want to control their AI tools, not the other way around.**

## License

SLLM is licensed under the GNU Affero General Public License v3.0 (AGPL-3.0-only).

See the [LICENSE](LICENSE) file for details.
