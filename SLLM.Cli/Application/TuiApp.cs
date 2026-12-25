using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using Point = System.Drawing.Point;
using System.Text;
using SLLM.Cli.Commands;
using SLLM.Cli.Models;
using SLLM.Cli.Rendering;
using SLLM.Core.Configuration;
using SLLM.Core.Models;
using SLLM.Core.Models.Events;
using SLLM.Core.Services;
using SLLM.Core.Workspaces;
using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace SLLM.Cli.Application;

internal sealed class TuiApp(
    ConsoleApp chat, CommandRouter router, ConsoleRenderer renderer, CliState state,
    SessionManager sessions, ModelManager models, ProviderManager providers, ProviderTemplateService providerTemplates,
    WorkspaceManager workspaces)
    : ICommandDisplay
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(50);
    private readonly ConcurrentQueue<Action> _updates = new();
    private readonly TuiTranscript _transcript = new();
    private readonly Dictionary<Guid, TuiExecutionTrace> _recentTraces = [];
    private readonly Queue<Guid> _traceOrder = new();
    private readonly SortedDictionary<int, int> _traceRows = [];
    private readonly Queue<string> _activityLines = new();
    private IApplication _app = null!;
    private Window _window = null!;
    private TextView _input = null!;
    private TextView _chat = null!;
    private TextView? _activity;
    private Label _status = null!;
    private Label _activityHint = null!;
    private Button _modelProviderSelector = null!;
    private Button _workspaceSelector = null!;
    private CancellationTokenSource? _operation;
    private Task? _worker;
    private Action? _onOperationFinished;
    private bool _closing;
    private bool _openedModelsAndProviders;
    private bool _chatDirty;
    private bool _activityDirty;
    private bool _follow = true;
    private int _unreadActivity;
    private string _phase = "Ready";
    private string _sessionTitle = "New chat";

    CancellationToken ICommandDisplay.CancellationToken => _operation?.Token ?? CancellationToken.None;

    internal bool TryRun()
    {
        using var app = Terminal.Gui.App.Application.Create();
        try
        {
            app.Init();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException)
        {
            return false;
        }

        Run(app);
        return true;
    }

    internal void Run(IApplication app)
    {
        _app = app;
        using var window = new Window { BorderStyle = LineStyle.None, ShadowStyle = ShadowStyles.None };
        _window = window;
        BuildLayout();
        ReloadTranscript();
        renderer.Display = this;
        app.Keyboard.KeyDown += OnKeyDown;
        app.Mouse.MouseEvent += OnMouse;
        var refresh = app.AddTimeout(RefreshInterval, Refresh);
        try
        {
            _input.SetFocus();
            app.Run(window);
        }
        finally
        {
            if (refresh != null)
                app.RemoveTimeout(refresh);
            app.Keyboard.KeyDown -= OnKeyDown;
            app.Mouse.MouseEvent -= OnMouse;
            // Ask any outstanding I/O to unwind before restoring the plain renderer.
            _operation?.Cancel();
            _worker?.GetAwaiter().GetResult();
            _operation?.Dispose();
            _operation = null;
            renderer.Display = null;
        }
    }

    private void BuildLayout()
    {
        TuiTheme.Apply(_window, TuiTheme.Background);
        var brand = Caption("▌ SLLM", TuiTheme.FocusedAccent);
        brand.X = 1;
        brand.Width = 7;
        _status = Caption("", TuiTheme.Secondary);
        _status.X = 9;
        _status.Width = Dim.Fill(2);
        var composer = new View
        {
            X = 2, Y = Pos.AnchorEnd(10), Width = Dim.Fill(2), Height = 8, CanFocus = true
        };
        TuiTheme.Apply(composer, TuiTheme.Surface);
        var prompt = Caption("▎ Message", TuiTheme.Secondary, TuiTheme.Surface);
        prompt.X = 1;
        _input = Pane(readOnly: false, TuiTheme.Surface);
        _input.X = 2;
        _input.Y = 1;
        _input.Width = Dim.Fill(2);
        _input.Height = 5;
        _input.HasFocusChanged += (_, _) => TuiTheme.Apply(prompt, TuiTheme.Surface,
            _input.HasFocus ? TuiTheme.FocusedAccent : TuiTheme.Secondary);
        _modelProviderSelector = Selector(0, 66, "Models & providers", OpenModelsAndProviders);
        _workspaceSelector = Selector(66, 33, "Workspace", OpenWorkspaces);
        composer.Add(prompt, _input, _modelProviderSelector, _workspaceSelector);

        _chat = Pane(readOnly: true, TuiTheme.Background);
        _chat.X = 2;
        _chat.Y = 2;
        _chat.Width = Dim.Fill(2);
        _chat.Height = Dim.Fill(composer) - 1;
        var chatSize = _chat.Viewport.Size;
        _chat.ViewportChanged += (_, _) =>
        {
            if (chatSize == _chat.Viewport.Size)
                return;
            chatSize = _chat.Viewport.Size;
            _chatDirty = true;
        };
        var keys = Caption("Enter Send   Ctrl+J Newline   F1 Commands   F2 Sessions   F3 Models/Providers   F4 Workspaces", TuiTheme.Secondary);
        keys.X = 2;
        keys.Y = Pos.AnchorEnd(2);
        _activityHint = Caption("", TuiTheme.Secondary);
        _activityHint.X = 2;
        _activityHint.Y = Pos.AnchorEnd(1);
        _window.Add(brand, _status, _chat, composer, keys, _activityHint);
    }

    private void OnMouse(object? sender, Mouse mouse)
    {
        if (mouse.Handled || !ReferenceEquals(_app.TopRunnable, _window))
            return;
        var position = _chat.ScreenToViewport(mouse.ScreenPosition);
        if (position.X < 0 || position.X >= _chat.Viewport.Width ||
            position.Y < 0 || position.Y >= _chat.Viewport.Height)
            return;
        if (mouse.Flags.HasFlag(MouseFlags.WheeledUp) || mouse.Flags.HasFlag(MouseFlags.WheeledDown))
        {
            ScrollConversation(mouse.Flags.HasFlag(MouseFlags.WheeledUp) ? -3 : 3);
            mouse.Handled = true;
        }
        else if (mouse.Flags.HasFlag(MouseFlags.LeftButtonPressed) && ToggleTraceAt(_chat.Viewport.Y + position.Y))
            mouse.Handled = true;
    }

    private static Button Selector(int offset, int width, string label, Action open)
    {
        var button = new Button
        {
            Title = label, X = Pos.Percent(offset), Y = 6, Width = Dim.Percent(width), Height = 2,
            CanFocus = true, NoDecorations = true, NoPadding = true, ShadowStyle = ShadowStyles.None, BorderStyle = LineStyle.None,
            HotKeySpecifier = new Rune('\0')
        };
        button.Margin!.Thickness = new Thickness(0);
        button.Border!.Thickness = new Thickness(0);
        button.Padding!.Thickness = new Thickness(0);
        TuiTheme.Apply(button, TuiTheme.Surface, control: true);
        button.Accepting += (_, e) => { e.Handled = true; open(); };
        return button;
    }

    private static TextView Pane(bool readOnly, Color background)
    {
        TextView view = readOnly ? new StyledTextView() : new TextView();
        view.Width = Dim.Fill();
        view.Height = Dim.Fill();
        view.BorderStyle = LineStyle.None;
        view.WordWrap = true;
        view.Multiline = true;
        view.TabKeyAddsTab = false;
        view.ReadOnly = readOnly;
        view.CanFocus = true;
        TuiTheme.Apply(view, background);
        return view;
    }

    // Terminal.Gui 2.5 replaces normal cell attributes in read-only views.
    private sealed class StyledTextView : TextView
    {
        protected override void OnDrawReadOnlyColor(List<Cell> line, int idxCol, int idxRow)
        {
            if (line[idxCol].Attribute is { } ink)
                SetAttribute(ink);
            else
                base.OnDrawReadOnlyColor(line, idxCol, idxRow);
        }
    }

    private static Label Caption(string text, Color foreground, Color? background = null)
    {
        var label = new Label { Text = text, Width = Dim.Fill(), Height = 1, HotKeySpecifier = new Rune('\0') };
        TuiTheme.Apply(label, background ?? TuiTheme.Background, foreground);
        return label;
    }

    private void OnKeyDown(object? sender, Key key)
    {
        // Nested dialogs own the keyboard while they are the top runnable.
        if (key.Handled || !ReferenceEquals(_app.TopRunnable, _window))
            return;

        if (_input.HasFocus && (key == Key.Enter.WithShift || key == Key.Enter.WithAlt ||
            key == Key.Enter.WithCtrl || key == Key.J.WithCtrl))
        {
            key.Handled = true;
            _input.InvokeCommand(Command.NewLine);
        }
        else if (key == Key.Enter && _input.HasFocus)
        {
            key.Handled = true;
            Submit();
        }
        else if (key == Key.F5 || (_chat.HasFocus && key == Key.Enter))
        {
            key.Handled = true;
            if (!_chat.HasFocus || !ToggleTraceAt(_chat.CurrentRow))
            {
                if (_transcript.LastTraceRow is int last)
                    foreach (var (row, logical) in _traceRows)
                        if (logical == last) { ToggleTraceAt(row); break; }
            }
        }
        else if (key == Key.PageUp || key == Key.PageDown)
        {
            key.Handled = true;
            ScrollConversation(Math.Max(1, _chat.Viewport.Height - 1) * (key == Key.PageUp ? -1 : 1));
        }
        else if (_chat.HasFocus && (key == Key.CursorUp || key == Key.CursorDown))
        {
            var rows = _traceRows.Keys;
            int? next = key == Key.CursorUp
                ? rows.Where(row => row < _chat.CurrentRow).Select(row => (int?)row).LastOrDefault()
                : rows.Where(row => row > _chat.CurrentRow).Select(row => (int?)row).FirstOrDefault();
            if (next is int row)
            {
                key.Handled = true;
                SelectTraceRow(row);
            }
        }
        else if (key == Key.F6)
        {
            key.Handled = true;
            ShowActivity();
        }
        else if (key == Key.Esc || key == Key.C.WithCtrl || key == Key.Q.WithCtrl)
        {
            // Preserve copy in a focused pane while idle.
            if (key == Key.C.WithCtrl && _operation == null)
                return;

            key.Handled = true;
            if (key == Key.Q.WithCtrl)
                _closing = true;
            if (_operation != null)
            {
                _phase = "Cancelling";
                _operation.Cancel();
            }
            else if (_closing)
                _app.RequestStop(_window);
        }
        else if (key == Key.F1 || key == Key.F2 || key == Key.F3 || key == Key.F4 || key == Key.N.WithCtrl)
        {
            key.Handled = true;
            if (_operation != null)
                return;

            if (key == Key.F1)
            {
                var entries = router.Commands.OrderBy(c => c.Name)
                    .Select(c => (Label: $"{c.Name,-12} {c.Description}", Command: c.Name)).ToArray();
                Pick("Commands", entries, execute: false);
            }
            else if (key == Key.F2)
                OpenSessions();
            else if (key == Key.F3)
                OpenModelsAndProviders();
            else if (key == Key.F4)
                OpenWorkspaces();
            else
                StartDraft();
        }
    }

    private void IndexTraceRows()
    {
        _traceRows.Clear();
        using var traceRows = _transcript.TraceRows.GetEnumerator();
        bool pending = traceRows.MoveNext();
        for (int row = 0; pending && row < _chat.Lines; row++)
        {
            if (_chat.GetLine(row).Any(cell => cell.Attribute == TuiTranscript.TraceMarker && cell.Grapheme is "▾" or "▸"))
            {
                _traceRows[row] = traceRows.Current;
                pending = traceRows.MoveNext();
            }
        }
    }

    private int ScrollLimit => Math.Max(0, _chat.Lines - Math.Max(1, _chat.Viewport.Height));

    private void ScrollConversation(int delta)
    {
        int top = Math.Clamp(_chat.Viewport.Y + delta, 0, ScrollLimit);
        _follow = top >= ScrollLimit;
        _chat.ScrollTo(new Point(0, top));
    }

    private void SelectTraceRow(int row)
    {
        _chat.SetFocus();
        _chat.InsertionPoint = new Point(0, row);
        int top = Math.Clamp(row - Math.Max(0, _chat.Viewport.Height / 3), 0, ScrollLimit);
        _chat.ScrollTo(new Point(0, top));
        _follow = top >= ScrollLimit;
    }

    private bool ToggleTraceAt(int row)
    {
        if (!_traceRows.TryGetValue(row, out int logical) || !_transcript.Toggle(logical))
            return false;
        SelectTraceRow(row);
        _follow = false;
        _chatDirty = true;
        return true;
    }

    private void OpenModelsAndProviders()
    {
        if (_operation != null || _closing) return;
        while (true)
        {
            var catalog = providers.GetProviders();
            var enabledProviders = catalog.Where(p => p.Value.Enabled).ToArray();
            bool hasChatGpt = enabledProviders.Any(p => p.Value.Type == ProviderType.ChatGPT &&
                !string.IsNullOrWhiteSpace(p.Value.CredentialId));
            if (!_openedModelsAndProviders)
            {
                _openedModelsAndProviders = true;
                if (hasChatGpt)
                {
                    StartCommand("/provider refresh-models", OpenModelsAndProviders);
                    return;
                }
            }

            var entries = new List<(string Label, string Value)> { ("Add provider…", "add-provider") };
            if (enabledProviders.Length > 0)
                entries.Add(("Add model…", "add-model"));
            if (hasChatGpt)
                entries.Add(("Refresh ChatGPT models…", "refresh-chatgpt-models"));
            if (catalog.Count > 0)
            {
                entries.Add(("Edit provider…", "edit-provider"));
                entries.Add(("Remove provider…", "remove-provider"));
            }
            entries.AddRange(enabledProviders.SelectMany(p => p.Value.Models.Keys.Select(m =>
                ($"{(p.Key == models.ActiveProviderId && m == models.ActiveModelId ? "✓ " : "")}{p.Key}/{m}",
                 $"/model {p.Key} {m}"))));

            switch (PickValue("Models and providers", entries.ToArray()))
            {
                case "add-provider":
                    if (PickNewProviderCommand() is { } addCommand)
                    {
                        StartCommand(addCommand, OpenModelsAndProviders);
                        return;
                    }
                    break;
                case "add-model":
                    if (PickValue("Add model: select provider", ProviderEntries(enabledProviders)) is { } providerId)
                        AddModel(providerId);
                    break;
                case "refresh-chatgpt-models":
                    StartCommand("/provider refresh-models", OpenModelsAndProviders);
                    return;
                case "edit-provider":
                    if (PickValue("Edit provider", ProviderEntries(catalog)) is { } editId)
                    {
                        StartCommand($"/provider edit {editId}", OpenModelsAndProviders);
                        return;
                    }
                    break;
                case "remove-provider":
                    if (PickValue("Remove provider", ProviderEntries(catalog)) is { } removeId)
                    {
                        StartCommand($"/provider remove {removeId}", OpenModelsAndProviders);
                        return;
                    }
                    break;
                case { } modelCommand:
                    StartCommand(modelCommand);
                    return;
                default:
                    _input.SetFocus();
                    return;
            }
        }
    }

    private static (string Label, string Value)[] ProviderEntries(
        IEnumerable<KeyValuePair<string, ProviderOptions>> catalog) => catalog.Select(p =>
        ($"{p.Key} · {p.Value.Name}{(p.Value.Enabled ? "" : " (disabled)")}", p.Key)).ToArray();

    private string? PickNewProviderCommand()
    {
        string? templateId = PickValue("Add provider: select template", providerTemplates.GetTemplates()
            .Select(id => ($"{id} · {providerTemplates.GetTemplate(id).Configuration.Name}", id)).ToArray());
        if (templateId == null)
            return null;
        string? id = PromptValue("Add provider", "Provider ID (unique, without spaces)", templateId, secret: false)?.Trim();
        if (id == null)
            return null;
        if (id.Length == 0 || id.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            AddActivity("Enter a provider ID without spaces or control characters.");
            return null;
        }
        return $"/provider add {templateId} {id}";
    }

    private void AddModel(string providerId)
    {
        string? modelId = PromptValue("Add model", $"Model ID for '{providerId}'", "", secret: false);
        if (modelId == null)
            return;

        try
        {
            providers.AddModel(providerId, modelId);
            AddActivity($"Added model '{modelId.Trim()}' to provider '{providerId}'.");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException
            or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            AddActivity($"Could not add model: {ex.Message}");
        }
    }

    private void OpenWorkspaces()
    {
        if (_operation != null) return;
        Pick("Workspaces", workspaces.GetWorkspaces().Select(w =>
                ($"{(w.Id == state.ActiveWorkspaceId ? "✓ " : "")}{w.Name} · {w.RootPath}", $"/workspace open {w.Id}"))
            .Prepend(("No workspace", "/workspace close"))
            .Prepend(("Create new folder…", "/workspace create"))
            .Prepend(("Open / add existing folder…", "/workspace add")).ToArray());
    }

    private void OpenSessions()
    {
        var names = workspaces.GetWorkspaces().ToDictionary(w => w.Id, w => w.Name);
        Pick("Resume session", sessions.GetSessions().Select(s =>
            ($"{s.Title} · {(s.WorkspaceId is { } id ? names.GetValueOrDefault(id, "Missing workspace") : "No workspace")}",
             $"/resume {s.Id}")).ToArray());
    }

    private void StartDraft()
    {
        state.ActiveSessionId = null;
        ReloadTranscript();
        _input.SetFocus();
    }

    private void Pick(string title, (string Label, string Command)[] entries, bool execute = true)
    {
        string? command = PickValue(title, entries);
        if (command != null && execute)
            StartCommand(command);
        else if (command == "/workspace")
            OpenWorkspaces();
        else if (command != null)
        {
            // Keep an existing draft rather than silently replacing it.
            if (string.IsNullOrWhiteSpace(_input.Text))
            {
                _input.Text = command + " ";
                _input.MoveEnd();
            }
            else
                AddActivity($"Selected {command}. Clear the composer or enter it manually.");
            _input.SetFocus();
        }
    }

    private string? PickValue(string title, (string Label, string Value)[] entries)
    {
        if (entries.Length == 0)
        {
            AddActivity($"{title}: no entries available.");
            return null;
        }

        using var dialog = Modal(title, Math.Clamp(entries.Max(x => x.Label.Length) + 10, 44, 82),
            Math.Min(entries.Length, 10) + 7);
        var searchLabel = Caption("Filter", TuiTheme.Secondary, TuiTheme.Surface);
        searchLabel.Y = 2;
        searchLabel.Width = 7;
        var search = new TextField { X = 7, Y = 2, Width = Dim.Fill(), Height = 1 };
        TuiTheme.Apply(search, TuiTheme.Separator, control: true);
        var list = new ListView { Y = 3, Width = Dim.Fill(), Height = Dim.Fill(1), BorderStyle = LineStyle.None };
        TuiTheme.Apply(list, TuiTheme.Surface, control: true);
        var hint = Caption("↑/↓ Navigate   Enter Select   Esc Close", TuiTheme.Secondary, TuiTheme.Surface);
        hint.Y = Pos.AnchorEnd(1);
        dialog.Add(searchLabel, search, list, hint);
        (string Label, string Value)[] matches = [];
        list.RowRender += (_, e) =>
        {
            if (e.Row == list.SelectedItem && matches.Length != 0)
                e.RowAttribute = new Terminal.Gui.Drawing.Attribute(TuiTheme.FocusedAccent, TuiTheme.Selection);
        };
        void Filter()
        {
            string query = search.Text.Trim();
            matches = entries.Where(x => x.Label.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                x.Value.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            list.SetSource(new ObservableCollection<string>(matches.Length == 0
                ? ["  No matches"] : matches.Select(x => "  " + TerminalText.Safe(x.Label, true))));
            list.SelectedItem = 0;
        }
        search.ValueChanged += (_, _) => Filter();
        Filter();
        string? value = null;
        void Accept()
        {
            if (list.SelectedItem is int index && index >= 0 && index < matches.Length)
            {
                value = matches[index].Value;
                _app.RequestStop(dialog);
            }
        }
        list.Accepting += (_, e) =>
        {
            Accept();
            e.Handled = true;
        };
        search.KeyDown += (_, key) =>
        {
            if (key == Key.Enter)
            {
                Accept();
                key.Handled = true;
            }
            else if (key == Key.CursorDown || key == Key.CursorUp)
            {
                if (matches.Length > 0)
                {
                    list.SelectedItem = Math.Clamp((list.SelectedItem ?? 0) + (key == Key.CursorDown ? 1 : -1), 0, matches.Length - 1);
                    list.EnsureSelectedItemVisible();
                }
                key.Handled = true;
            }
        };
        search.SetFocus();
        _app.Run(dialog);
        _input.SetFocus();
        return value;
    }

    private void Submit()
    {
        if (_operation != null)
            return;
        string prompt = _input.Text;
        string command = prompt.TrimStart();
        if (command.Length == 0)
            return;
        if (command.StartsWith('/'))
        {
            if (command.TrimEnd().Contains('\n'))
            {
                AddActivity("Slash commands must fit on one line.");
                return;
            }
            _input.Text = "";
            StartCommand(command.TrimEnd());
            return;
        }

        Guid? sessionId;
        try
        {
            sessionId = chat.PrepareChat(prompt);
            if (sessionId == null)
                return;
            _sessionTitle = sessions.GetSession(sessionId.Value)?.Title ?? "Chat";
        }
        catch (Exception)
        {
            AddActivity("Could not prepare the chat session.");
            return;
        }

        _input.Text = "";
        _follow = true;
        var trace = new TuiExecutionTrace();
        _transcript.LiveTrace = trace;
        _transcript.User(prompt);
        _chatDirty = true;
        Start("Generating", token => GenerateAsync(sessionId.Value, prompt, trace, token));
    }

    private void StartCommand(string command, Action? onFinished = null)
    {
        _input.SetFocus();
        Start("Command", async token =>
        {
            Guid? previousSession = state.ActiveSessionId;
            await router.TryExecuteAsync(command);
            // Explicitly reloading the same session also restores a cleared transcript.
            bool resumed = command.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var name, var id] &&
                name.Equals("/resume", StringComparison.OrdinalIgnoreCase) &&
                Guid.TryParse(id, out var selected) && selected == state.ActiveSessionId;
            _updates.Enqueue(() =>
            {
                if (previousSession != state.ActiveSessionId || resumed)
                    ReloadTranscript();
                else
                    _sessionTitle = state.ActiveSessionId is { } session ? sessions.GetSession(session)?.Title ?? "Chat" : "New chat";
            });
        }, onFinished);
    }

    private void Start(string phase, Func<CancellationToken, Task> work, Action? onFinished = null)
    {
        _phase = phase;
        _onOperationFinished = onFinished;
        var source = _operation = new CancellationTokenSource();
        var token = source.Token;
        _worker = Task.Run(async () =>
        {
            try
            {
                await work(token);
            }
            catch (OperationCanceledException)
            {
                _updates.Enqueue(() => AddActivity("Operation cancelled."));
            }
            catch (Exception)
            {
                _updates.Enqueue(() => AddActivity($"{phase} failed. Check the model, provider or workspace configuration."));
            }
        });
    }

    private async Task GenerateAsync(Guid session, string prompt, TuiExecutionTrace trace, CancellationToken token)
    {
        var timer = new GenerationTimer();
        UsageEvent? usage = null;
        var finish = GenerationFinishReason.Unknown;
        var clock = Stopwatch.StartNew();
        string? failure = null;
        bool reportedThinking = false;
        try
        {
            await foreach (var item in chat.StreamChat(session, prompt, token, execution =>
            {
                if (execution is ModelIterationStartedEvent)
                    reportedThinking = false;
                var elapsed = clock.Elapsed;
                _updates.Enqueue(() => ObserveExecution(trace, session, execution, elapsed));
            }))
            {
                timer.Observe(item);
                switch (item)
                {
                    case TextDeltaEvent answer:
                        _updates.Enqueue(() =>
                        {
                            _transcript.Append(answer.Text);
                            _chatDirty = true;
                        });
                        break;
                    case ReasoningDeltaEvent { Text.Length: > 0 } when !reportedThinking:
                        reportedThinking = true;
                        _updates.Enqueue(() =>
                        {
                            if (trace.Iteration is { HasReasoning: false } iteration)
                            {
                                iteration.HasReasoning = true;
                                _chatDirty = true;
                            }
                        });
                        break;
                    case UsageEvent value:
                        usage = value;
                        _updates.Enqueue(() =>
                        {
                            if (trace.Iteration is { } iteration) iteration.Usage = value;
                            _chatDirty = true;
                        });
                        break;
                    case GenerationCompletedEvent completed:
                        finish = completed.Reason;
                        break;
                }
            }
            AddActivityFromWorker($"Generation finished · {finish}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !token.IsCancellationRequested)
        {
            // Do not surface raw provider bodies or exception messages in the trace.
            failure = ex is HttpRequestException { StatusCode: { } status }
                ? $"Provider rejected the request (HTTP {(int)status})."
                : $"Generation error ({ex.GetType().Name}).";
            throw;
        }
        finally
        {
            bool complete = !token.IsCancellationRequested && finish == GenerationFinishReason.Stop;
            var metrics = timer.Complete();
            var elapsed = clock.Elapsed;
            _updates.Enqueue(() =>
            {
                _transcript.FinishAnswer();
                string outcome = failure != null ? "Failed" : token.IsCancellationRequested ? "Cancelled" : complete ? "Completed" : $"Incomplete · {finish}";
                trace.EndIteration(outcome, elapsed);
                if (failure != null)
                    trace.Entries.Add(new() { Label = failure });
                trace.Progress = $"{outcome} · {trace.Tools.Count} tool call{(trace.Tools.Count == 1 ? "" : "s")} · {metrics.TotalDuration.TotalSeconds:F2}s";
                trace.IsComplete = true;
                trace.Expanded = failure != null;
                _transcript.LiveTrace = null;
                _transcript.AddTrace(trace);
                if (trace.UserMessageId != Guid.Empty)
                {
                    _recentTraces.Add(trace.UserMessageId, trace);
                    _traceOrder.Enqueue(trace.UserMessageId);
                    if (_traceOrder.Count > 32)
                    {
                        _recentTraces.Remove(_traceOrder.Dequeue(), out var expired);
                        if (expired != null) _transcript.RemoveTrace(expired);
                    }
                }
                _chatDirty = true;
            });
            if (usage != null)
                renderer.WriteUsage(usage);
            renderer.WriteMetrics(metrics);
        }
    }

    private void ObserveExecution(TuiExecutionTrace trace, Guid session, ExecutionEvent execution, TimeSpan elapsed)
    {
        switch (execution)
        {
            case TurnStartedEvent turn when turn.SessionId == session:
                trace.UserMessageId = turn.UserMessageId;
                break;
            case ModelIterationStartedEvent round:
                trace.Progress = $"Model iteration {round.Number}";
                trace.Iteration = new() { Label = trace.Progress, Started = elapsed };
                trace.Entries.Add(trace.Iteration);
                break;
            case ModelIterationFinishedEvent round:
                trace.EndIteration(round.Reason.ToString(), elapsed);
                break;
            case ToolExecutionEvent tool:
                string label = $"{tool.Name} · {tool.State}";
                trace.Progress = label;
                if (tool.State == ToolExecutionState.Running)
                {
                    var entry = new TuiExecutionTrace.Entry { Label = label, Details = "Arguments withheld" };
                    trace.Tools.Add(tool.Number, entry);
                    trace.Entries.Add(entry);
                }
                else if (trace.Tools.TryGetValue(tool.Number, out var entry))
                {
                    entry.Label = $"{label} · {tool.Duration.TotalSeconds:F2}s";
                    string result = tool.Message ?? (tool.State == ToolExecutionState.Succeeded ? "Result contents withheld" : tool.State.ToString());
                    entry.Details = string.IsNullOrEmpty(tool.ErrorCode) ? result : $"{tool.ErrorCode}: {result}";
                    entry.File = tool.FileChange;
                    AddActivity(entry.Label + " · " + entry.Details);
                }
                break;
        }
        _chatDirty = true;
    }

    private bool Refresh()
    {
        Action? onFinished = null;
        // One redraw per pane per tick. Bound work per tick so input remains responsive.
        for (int i = 0; i < 512 && _updates.TryDequeue(out var update); i++)
            update();
        if (_worker?.IsCompleted == true && _updates.IsEmpty)
        {
            _worker.GetAwaiter().GetResult();
            _worker = null;
            _operation?.Dispose();
            _operation = null;
            _phase = "Ready";
            onFinished = _onOperationFinished;
            _onOperationFinished = null;
            if (_closing == false && !_chat.HasFocus && ReferenceEquals(_app.TopRunnable, _window))
                _input.SetFocus();
        }

        if (_chatDirty)
        {
            var position = _chat.Viewport.Location;
            var cursor = _chat.InsertionPoint;
            _chatDirty = false;
            _chat.IsSelecting = false;
            _chat.InsertionPoint = Point.Empty;
            _chat.Load(_transcript.Snapshot());
            IndexTraceRows();
            if (_follow)
                _chat.MoveEnd();
            else
            {
                _chat.InsertionPoint = new Point(0, Math.Clamp(cursor.Y, 0, Math.Max(0, _chat.Lines - 1)));
                _chat.ScrollTo(new Point(position.X, Math.Clamp(position.Y, 0, ScrollLimit)));
            }
        }
        RefreshActivity();
        _activityHint.Text = $"F5 Trace   F6 Activity{(_unreadActivity > 0 ? $" ({_unreadActivity})" : "")}   Esc Cancel   Ctrl+N New   Ctrl+Q Quit";
        if (_operation == null && (_closing || !state.IsRunning) && ReferenceEquals(_app.TopRunnable, _window))
            _app.RequestStop(_window);
        _status.Text = TerminalText.Safe($"{_sessionTitle}  ·  {_phase}", true);
        SetSelectorText(_modelProviderSelector, "Model", models.ActiveModelId is { } modelId
            ? $"{models.ActiveProviderId}/{modelId}" : null, "Models & providers");
        SetSelectorText(_workspaceSelector, "Workspace", workspaces.ActiveWorkspace?.Name);
        if (!_closing && state.IsRunning && ReferenceEquals(_app.TopRunnable, _window))
            onFinished?.Invoke();
        return true;
    }

    private static void SetSelectorText(Button button, string label, string? value, string? empty = null)
    {
        string text = TerminalText.Safe(value == null && empty != null ? empty : $"{label}: {value ?? "none"}", true);
        if (button.Title != text)
            button.Title = text;
    }

    private void ReloadTranscript()
    {
        _transcript.Clear();
        _follow = true;
        _chatDirty = _activityDirty = true;
        _sessionTitle = "New chat";
        if (state.ActiveSessionId is not { } id || sessions.GetSession(id) is not { } session)
            return;
        _sessionTitle = session.Title;
        TuiExecutionTrace? trace = null;
        foreach (var message in sessions.GetMessages(id))
        {
            switch (message.Role)
            {
                case MessageRole.User:
                    if (trace != null) _transcript.AddTrace(trace);
                    _recentTraces.TryGetValue(message.Id, out trace);
                    if (trace != null) trace.Expanded = false;
                    _transcript.User(message.Content);
                    break;
                case MessageRole.Assistant:
                    _transcript.Append(message.Content);
                    _transcript.FinishAnswer();
                    break;
                case MessageRole.Tool: continue; // Never replay raw tool results.
                default: _transcript.Note(message.Content); break;
            }
            if (message.IsIncomplete)
                _transcript.Note("Incomplete response", TuiTheme.Warning);
        }
        if (trace != null) _transcript.AddTrace(trace);
    }

    private void ShowToolResult(string name, bool? success)
    {
        string outcome = success switch { true => "succeeded", false => "failed", _ => "running" };
        string entry = $"Tool  ·  {TerminalText.Safe(name, true)}  ·  {outcome}";
        _transcript.Note(entry, success switch { true => TuiTheme.Success, false => TuiTheme.Warning, _ => TuiTheme.Secondary });
        AddActivity(entry);
        _chatDirty = true;
    }

    private static void TrimTail(StringBuilder text, int limit)
    {
        if (text.Length <= limit)
            return;
        int offset = text.Length - limit;
        if (char.IsLowSurrogate(text[offset]))
            offset++;
        text.Remove(0, offset);
    }

    private void AddActivity(string text)
    {
        var line = new StringBuilder(TerminalText.Safe(text));
        TrimTail(line, 4_000);
        _activityLines.Enqueue(line.ToString());
        if (_activityLines.Count > 200)
            _activityLines.Dequeue();
        _activityDirty = true;
        if (_activity == null)
            _unreadActivity = Math.Min(_unreadActivity + 1, 200);
    }

    private void AddActivityFromWorker(string text) => _updates.Enqueue(() => AddActivity(text));

    private void ShowActivity()
    {
        using var dialog = Modal("Activity", 88, 22);
        var log = Pane(readOnly: true, TuiTheme.Surface);
        log.Y = 2;
        log.Height = Dim.Fill(1);
        var hint = Caption("Esc Close  ·  Scroll to review command output and generation details", TuiTheme.Secondary, TuiTheme.Surface);
        hint.Y = Pos.AnchorEnd(1);
        dialog.Add(log, hint);
        dialog.KeyDown += (_, key) =>
        {
            if (key != Key.F6) return;
            key.Handled = true;
            _app.RequestStop(dialog);
        };
        _activity = log;
        _unreadActivity = 0;
        _activityDirty = true;
        RefreshActivity();
        log.SetFocus();
        try { _app.Run(dialog); }
        finally { _activity = null; }
    }

    private void RefreshActivity()
    {
        if (_activity is not { } log || !_activityDirty)
            return;
        var position = log.Viewport.Location;
        bool follow = log.Text.Length == 0 || log.CurrentRow == log.Lines - 1;
        log.Text = _activityLines.Count == 0 ? "No activity yet." : string.Join('\n', _activityLines);
        if (follow)
            log.MoveEnd();
        else
            log.ScrollTo(position);
        _activityDirty = false;
    }

    private Dialog Modal(string title, int width, int height)
    {
        var dialog = new Dialog
        {
            X = Pos.Center(), Y = Pos.Center(), BorderStyle = LineStyle.None, ShadowStyle = ShadowStyles.None,
            Width = Dim.Func(_ => Math.Max(1, Math.Min(width, _window.Viewport.Width - 2))),
            Height = Dim.Func(_ => Math.Max(1, Math.Min(height, _window.Viewport.Height - 2)))
        };
        dialog.Padding!.Thickness = new Thickness(2, 1, 2, 1);
        TuiTheme.Apply(dialog, TuiTheme.Surface);
        dialog.Add(Caption("▌ " + title, TuiTheme.FocusedAccent, TuiTheme.Surface));
        return dialog;
    }

    private Button ModalButton(Dialog dialog, string text, Action onClick, bool isDefault = false)
    {
        var button = new Button { Text = $" {text} ", IsDefault = isDefault, NoDecorations = true, ShadowStyle = ShadowStyles.None };
        TuiTheme.Apply(button, TuiTheme.Surface, control: true);
        button.Accepting += (_, e) => { onClick(); e.Handled = true; _app.RequestStop(dialog); };
        dialog.AddButton(button);
        if (button.SuperView is { } container && container != dialog)
            TuiTheme.Apply(container, TuiTheme.Surface);
        return button;
    }

    void ICommandDisplay.Write(string text) => AddActivityFromWorker(text);
    void ICommandDisplay.ToolResult(string name, bool success) => _updates.Enqueue(() => ShowToolResult(name, success));

    void ICommandDisplay.Clear() => _updates.Enqueue(() =>
    {
        _transcript.Clear();
        _activityLines.Clear();
        _unreadActivity = 0;
        _chatDirty = _activityDirty = true;
    });

    bool ICommandDisplay.Confirm(string label) => OnUi(() =>
    {
        using var dialog = Modal("Confirm", 62, 9);
        dialog.Add(ModalMessage(label));
        bool accepted = false;
        var no = ModalButton(dialog, "_No", () => { }, isDefault: true);
        ModalButton(dialog, "_Yes", () => accepted = true);
        no.SetFocus();
        _app.Run(dialog);
        return accepted;
    });

    string? ICommandDisplay.PickFolder() => OnUi(() =>
    {
        using var dialog = new OpenDialog { Title = "Open / add workspace folder", OpenMode = OpenMode.Directory };
        TuiTheme.Apply(dialog, TuiTheme.Surface);
        _app.Run(dialog);
        return dialog.FilePaths.SingleOrDefault();
    });

    private static Label ModalMessage(string text)
    {
        var label = Caption(TerminalText.Safe(text), TuiTheme.Text, TuiTheme.Surface);
        label.Y = 2;
        label.Height = 2;
        label.TextFormatter.WordWrap = true;
        return label;
    }

    string? ICommandDisplay.Prompt(string label, string value, bool secret) =>
        OnUi(() => PromptValue("Input", label, value, secret));

    private string? PromptValue(string title, string label, string value, bool secret)
    {
        using var dialog = Modal(title, 66, 10);
        var field = new TextField { Y = 4, Width = Dim.Fill(), Height = 1, Secret = secret, Text = secret ? "" : value };
        TuiTheme.Apply(field, TuiTheme.Separator, control: true);
        bool accepted = false;
        dialog.Add(ModalMessage(label), field);
        field.KeyDown += (_, key) =>
        {
            if (key != Key.Enter) return;
            key.Handled = true;
            accepted = true;
            _app.RequestStop(dialog);
        };
        ModalButton(dialog, "_OK", () => accepted = true, isDefault: true);
        ModalButton(dialog, "_Cancel", () => { });
        field.SetFocus();
        _app.Run(dialog);
        return accepted ? field.Text : null;
    }

    private T OnUi<T>(Func<T> action)
    {
        var token = _operation?.Token ?? CancellationToken.None;
        token.ThrowIfCancellationRequested();
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _app.Invoke(() =>
        {
            if (token.IsCancellationRequested)
                return;
            try { completion.TrySetResult(action()); }
            catch (Exception ex) { completion.TrySetException(ex); }
        });
        return completion.Task.WaitAsync(token).GetAwaiter().GetResult();
    }
}