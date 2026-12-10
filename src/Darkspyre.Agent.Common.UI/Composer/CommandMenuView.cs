using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

using Darkspyre.Agent.Common.UI.Controls;

namespace Darkspyre.Agent.Common.UI.Composer;

/// <summary>
/// The composer's commands: the built-in commands and feature namespaces matching a bare slash word, a namespace's
/// entries, arguments and completed values while the draft names it, and a prompt a feature command prepared, offered
/// for Review or Send now.
/// </summary>
/// <remarks>The menu is fed by its owner. Picking a command, entry, argument or value writes the composer's own text
/// box, which reports the new draft through <see cref="ComposerActions.DraftChanged"/> as typing does.</remarks>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "A control is never disposed: the menu cancels and releases its completion request when it leaves its window.")]
public sealed class CommandMenuView : UserControl
{
    private readonly CommandMenuActions actions;
    private readonly Action<string> setDraft;
    private readonly ContentControl offered = new();
    private readonly ContentControl commands = new();
    private Guid? session;
    private string? source;
    private string draft = string.Empty;
    private long draftRevision;
    private IReadOnlyList<CommandNamespace>? namespaces;
    private readonly Dictionary<(string? Source, Guid Session, string Namespace), IReadOnlyList<CommandNamespace>> catalogs = [];
    private readonly HashSet<(string? Source, Guid Session, string Namespace)> failedCatalogs = [];
    private readonly Dictionary<(string? Source, Guid Session, string Namespace), string> catalogErrors = [];
    private (string? Source, Guid Session, string Namespace)? catalogKey;
    private CancellationTokenSource? reading;
    private Task? load;
    private OfferedPrompt? offer;
    private CancellationTokenSource? completing;
    private (string Key, IReadOnlyList<string> Values, bool HasMore)? completion;
    private string? completionNote;
    private MenuShown? drawn;

    /// <summary>Creates the menu over the owner's command actions and the composer's draft writer.</summary>
    /// <param name="actions">The owner's command menu actions.</param>
    /// <param name="setDraft">Writes text into the composer's prompt box.</param>
    public CommandMenuView(CommandMenuActions actions, Action<string> setDraft)
    {
        this.actions = actions;
        this.setDraft = setDraft;
        StackPanel layout = new() { Spacing = 8 };
        layout.Children.Add(this.offered);
        layout.Children.Add(this.commands);
        this.Content = layout;
    }

    /// <summary>How long the menu waits for typing to pause before it asks for completions.</summary>
    internal TimeSpan CompletionDelay { get; set; } = TimeSpan.FromMilliseconds(150);

    /// <summary>How long a completion may take before manual entry is the only way on.</summary>
    internal TimeSpan CompletionTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Shows the menu for the supplied composer state.</summary>
    /// <param name="state">The owner's current composer state.</param>
    public void Show(ComposerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        string before = this.draft;
        Guid? beforeSession = this.session;
        string? beforeSource = this.source;
        string? beforeNamespace = ComposerCommandLine.Parse(before)?.Namespace;
        this.session = state.SessionId;
        this.source = state.Source;
        this.draft = state.Draft;
        this.draftRevision = state.DraftRevision;
        string? nextNamespace = ComposerCommandLine.Parse(this.draft)?.Namespace;
        (string? Source, Guid Session, string Namespace)? key = state.SessionId is { } sessionId
            ? (state.Source, sessionId, (nextNamespace ?? string.Empty).ToLowerInvariant()) : null;
        if (key != this.catalogKey)
        {
            this.reading?.Cancel();
            this.reading?.Dispose();
            this.reading = null;
            this.load = null;
            this.catalogKey = key;
            if (key is { } entered && nextNamespace is not null && beforeSession == state.SessionId
                && !string.Equals(beforeNamespace, nextNamespace, StringComparison.OrdinalIgnoreCase))
            {
                this.catalogs.Remove(entered);
                this.failedCatalogs.Remove(entered);
                this.catalogErrors.Remove(entered);
            }
            this.namespaces = key is { } selected ? this.catalogs.GetValueOrDefault(selected) : null;
        }
        if (before != "/" && this.draft == "/" && key is { } root && root.Namespace.Length == 0)
            this.failedCatalogs.Remove(root);
        if (beforeSession != state.SessionId || beforeSource != state.Source || before != state.Draft) this.RequestCompletion();
        this.LoadNamespaces();
        this.Render();
    }

    /// <summary>
    /// Runs the draft as a feature or built-in command. The result distinguishes a handled command from a draft to send,
    /// and says whether a handled command may clear the draft.
    /// </summary>
    /// <param name="submitted">The draft the person submitted.</param>
    internal async Task<(bool Handled, bool Clear)> RunAsync(string submitted)
    {
        string command = submitted.Trim();
        if (!command.StartsWith('/')) return (false, false);
        if (this.session is not { } sessionId) return (false, false);
        string? source = this.source;
        long revision = this.draftRevision;
        bool Current() => this.session == sessionId && this.source == source && this.draftRevision == revision && this.draft == submitted;
        void Say(string message) { if (Current()) this.actions.Say(message); }
        (string? Source, Guid Session, string Namespace)? key = this.catalogKey;
        await this.LoadNamespacesAsync();
        IReadOnlyList<CommandNamespace>? captured = key is { } selected ? this.catalogs.GetValueOrDefault(selected) : null;
        if (captured is null)
        {
            try
            {
                captured = await this.actions.Read(sessionId, source, CancellationToken.None);
                if (key is { } retried) this.PublishCatalog(retried, captured);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                Say(error.Message);
                return (true, false);
            }
        }
        CommandEntry? builtIn = captured.Where(item => item.BuiltIn).SelectMany(item => item.Entries)
            .FirstOrDefault(entry => string.Equals("/" + entry.Id, command, StringComparison.OrdinalIgnoreCase));
        if (builtIn is not null)
            return (true, await this.actions.RunBuiltIn(sessionId, source, builtIn.Id));
        if (ComposerCommandLine.Parse(command + " ") is not { } line || captured.FirstOrDefault(item => !item.BuiltIn
            && string.Equals(item.Id, line.Namespace, StringComparison.OrdinalIgnoreCase)) is not { } namespaceId)
        {
            if (command.Any(char.IsWhiteSpace)) return (false, false);
            Say($"{command} is not a command. Type / to see what is.");
            return (true, true);
        }
        if (namespaceId.Revision is null)
        {
            Say(namespaceId.Error ?? $"/{line.Namespace} is unavailable.");
            return (true, false);
        }
        if (line.Resolve(namespaceId) is not { } resolved)
        {
            if (line.Words.Count == 0)
            {
                Say($"Type a /{line.Namespace} command, or pick one below.");
                if (Current()) this.setDraft($"/{line.Namespace} ");
            }
            else Say($"/{line.Namespace} {string.Join(' ', line.Words)} is not a command. Pick one below.");
            return (true, false);
        }
        try
        {
            (string? message, CommandOffer? result) = await this.actions.Run(sessionId, source, namespaceId.Id, namespaceId.Revision ?? string.Empty,
                resolved.Entry.Id, resolved.Arguments, revision, command);
            this.offer = result is null
                ? message is null ? null : new(sessionId, source, null, message, revision)
                : new(result.SessionId, source, result, message, revision);
            return (true, result is null && message is null);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            if (key is { } failed) this.catalogs.Remove(failed);
            if (this.catalogKey == key) this.namespaces = null;
            Say(error.Message);
            return (true, false);
        }
        finally { this.Render(); }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        this.reading?.Cancel();
        this.reading?.Dispose();
        this.reading = null;
        this.load = null;
        this.completing?.Cancel();
        this.completing?.Dispose();
        this.completing = null;
    }

    private CommandNamespace? Find(string namespaceId) =>
        this.namespaces?.FirstOrDefault(candidate => string.Equals(candidate.Id, namespaceId, StringComparison.OrdinalIgnoreCase));

    private void LoadNamespaces() => _ = this.LoadNamespacesAsync();

    private async Task LoadNamespacesAsync()
    {
        if (this.namespaces is not null || this.catalogKey is not { } key || this.failedCatalogs.Contains(key)) return;
        Task pending = this.load ??= this.ReadNamespacesAsync(this.catalogKey.Value);
        await pending;
        if (ReferenceEquals(this.load, pending)) this.load = null;
    }

    private async Task ReadNamespacesAsync((string? Source, Guid Session, string Namespace) key)
    {
        CancellationTokenSource cancel = this.reading = new();
        long revision = this.draftRevision;
        string draft = this.draft;
        try
        {
            IReadOnlyList<CommandNamespace> read = await this.actions.Read(key.Session, key.Source, cancel.Token);
            if (this.reading != cancel || this.catalogKey != key) return;
            this.PublishCatalog(key, read);
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            if (this.reading == cancel && this.catalogKey == key)
            {
                this.failedCatalogs.Add(key);
                this.catalogErrors[key] = error.Message;
                if (key.Namespace.Length != 0 && this.session == key.Session && this.source == key.Source && this.draftRevision == revision && this.draft == draft)
                    this.actions.Say(error.Message);
                this.Render();
            }
        }
        finally
        {
            if (this.reading == cancel)
            {
                this.reading = null;
                cancel.Dispose();
            }
        }
    }

    private void PublishCatalog((string? Source, Guid Session, string Namespace) key, IReadOnlyList<CommandNamespace> read)
    {
        this.catalogs[key] = read;
        this.failedCatalogs.Remove(key);
        this.catalogErrors.Remove(key);
        if (this.catalogKey != key) return;
        this.namespaces = read;
        this.RequestCompletion();
        this.Render();
    }

    private void Render()
    {
        CommandNamespace? shown = ComposerCommandLine.Parse(this.draft) is { } line ? this.Find(line.Namespace) : null;
        string? catalogError = this.catalogKey is { } key ? this.catalogErrors.GetValueOrDefault(key) : null;
        MenuShown current = new(this.session, this.source, this.draft, this.offer, shown, this.completion, this.completionNote, this.namespaces, catalogError);
        if (current == this.drawn) return;
        this.drawn = current;
        this.offered.Content = this.offer is { } prepared && prepared.Session == this.session && prepared.Source == this.source ? this.Offered(prepared) : null;
        this.commands.Content = this.Commands();
    }

    private StackPanel Offered(OfferedPrompt current)
    {
        StackPanel block = new() { Spacing = 6 };
        block.Classes.Add("prepared-prompt");
        Avalonia.Automation.AutomationProperties.SetName(block, "Prepared prompt");
        if (current.Message is { } message) block.Children.Add(Forms.Text(message, "note"));
        WrapPanel actions = new() { ItemSpacing = 6, LineSpacing = 6 };
        actions.Classes.Add("prepared-actions");
        if (current.Offer is not { } prompt)
        {
            actions.Children.Add(Forms.Button("Dismiss", "ghost", this.DismissOffered, ButtonSize.Small));
            block.Children.Add(actions);
            return block;
        }
        block.Children.Add(Forms.Text(prompt.Text.Length <= 1200 ? prompt.Text : prompt.Text[..1200] + "…", "prepared-preview"));
        if (prompt.Attachments.Count > 0)
            block.Children.Add(Forms.Text(prompt.Attachments.Count == 1 ? "1 attachment" : $"{prompt.Attachments.Count} attachments", "note"));
        foreach (OfferDiagnostic diagnostic in prompt.Diagnostics)
            block.Children.Add(Forms.Text(diagnostic.Message, diagnostic.Blocking ? "attach-error" : "note"));
        if (current.Conflict)
        {
            block.Children.Add(Forms.Text("The draft changed while the prompt was prepared. Replacing it discards what is there now.", "attach-error"));
            actions.Children.Add(Forms.Button("Replace draft", "primary", this.ReplaceDraft, ButtonSize.Small));
        }
        else actions.Children.Add(Forms.Button("Review", "primary", this.ReviewOffered, ButtonSize.Small));
        Button send = Forms.Button("Send now", "outline", this.SendOfferedAsync, ButtonSize.Small, !prompt.BlocksSend && !current.Sending);
        ToolTip.SetTip(send, prompt.BlocksSend ? "A required part of this prompt cannot be sent as prepared. Review it instead." : "Queue this prompt now");
        actions.Children.Add(send);
        actions.Children.Add(Forms.Button("Dismiss", "ghost", this.DismissOffered, ButtonSize.Small));
        block.Children.Add(actions);
        return block;
    }

    private StackPanel? Commands()
    {
        if (this.session is null) return null;
        StackPanel list = new() { Spacing = 2 };
        list.Classes.Add("commands");
        if (this.draft.StartsWith('/') && !this.draft.Any(char.IsWhiteSpace))
        {
            string typed = this.draft[1..];
            if (this.catalogKey is { } key && this.catalogErrors.TryGetValue(key, out string? error))
                list.Children.Add(Forms.Text(error, "attach-error", "command-status"));
            foreach (CommandEntry builtIn in (this.namespaces ?? []).Where(item => item.BuiltIn).SelectMany(item => item.Entries)
                         .Where(item => item.Id.StartsWith(typed, StringComparison.OrdinalIgnoreCase)))
                list.Children.Add(Command("/" + builtIn.Id, builtIn.Description, () => this.setDraft("/" + builtIn.Id)));
            foreach (CommandNamespace choice in (this.namespaces ?? []).Where(item => !item.BuiltIn
                         && item.Id.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                         .OrderBy(item => item.Id, StringComparer.Ordinal))
                list.Children.Add(Command("/" + choice.Id, choice.DisplayName + " commands", () => this.UseCommand(choice)));
            return list.Children.Count > 0 ? list : null;
        }
        if (ComposerCommandLine.Parse(this.draft) is not { } line) return null;
        list.Classes.Add("namespace-commands");
        if (this.namespaces is null)
        {
            list.Children.Add(Forms.Text($"Loading /{line.Namespace} commands…", "note", "command-status"));
            return list;
        }
        if (this.Find(line.Namespace) is not { } namespaceId)
        {
            list.Children.Add(Forms.Text($"/{line.Namespace} is no longer offered.", "note", "command-status"));
            return list;
        }
        if (namespaceId.Revision is null)
        {
            list.Children.Add(Forms.Text(namespaceId.Error ?? $"No /{line.Namespace} command matches.", "attach-error", "command-status"));
            return list;
        }
        if (line.Resolve(namespaceId) is { Entry: { TextArgument: null } entry })
        {
            list.Children.Add(Forms.Text($"/{line.Namespace} {string.Join(' ', entry.Words)}{(entry.Description is { } purpose ? $" — {purpose}" : "")}",
                "command-heading"));
            foreach (CommandArgument argument in entry.Arguments)
                list.Children.Add(Command($"{argument.Name}={(argument.Required ? "" : "?")}",
                    (argument.Required ? "Required. " : "Optional. ") + argument.Description, () => this.UseArgument(argument), "composer-argument"));
            if (this.completion is { } values && values.Key == CompletionKey(this.session, this.source, line, namespaceId))
            {
                foreach (string value in values.Values)
                    list.Children.Add(Command(value, null, () => this.UseValue(value), "composer-value"));
                if (values.HasMore) list.Children.Add(Forms.Text("More values exist. Keep typing to narrow them.", "note", "command-status"));
            }
            if (this.completionNote is { } note) list.Children.Add(Forms.Text(note, "note", "command-status"));
            return list;
        }
        IReadOnlyList<CommandEntry> matching = line.Matching(namespaceId);
        IReadOnlyList<CommandEntry> text = line.TextEntries(namespaceId);
        CommandEntry[] entries = [.. namespaceId.Entries.Where(entry => matching.Contains(entry) || text.Contains(entry))];
        if (entries.Length == 0) list.Children.Add(Forms.Text($"No /{line.Namespace} command matches.", "note", "command-status"));
        foreach (CommandEntry option in entries)
        {
            string name = string.Join(' ', ["/" + line.Namespace, .. option.Words]);
            if (option.TextArgument is { } free) name += $" <{free.Name}>";
            list.Children.Add(Command(name, option.Description, () => this.UseEntry(line.Namespace, option)));
        }
        return list;
    }

    private static Button Command(string name, string? what, Action use, string? kind = null)
    {
        StackPanel content = new() { Orientation = Orientation.Horizontal, Spacing = 10 };
        content.Children.Add(Forms.Text(name, "command-name"));
        if (what is not null) content.Children.Add(Forms.Text(what, "command-what"));
        Button button = Forms.Button(name, "ghost", use);
        button.Content = content;
        button.Classes.Add("command");
        if (kind is not null) button.Classes.Add(kind);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        return button;
    }

    private static string CompletionKey(Guid? session, string? source, ComposerCommandLine line, CommandNamespace namespaceId) =>
        $"{source}\n{session:N}\n{line.Namespace.ToLowerInvariant()}\n{namespaceId.Revision}\n{string.Join(' ', line.Words)}\n"
        + string.Join("\n", line.Arguments.Select(pair => pair.Key + "=" + pair.Value));

    private void RequestCompletion()
    {
        this.completing?.Cancel();
        this.completing?.Dispose();
        this.completing = null;
        this.completionNote = null;
        if (this.session is not { } sessionId || ComposerCommandLine.Parse(this.draft) is not { Typing: { } typing } line
            || this.Find(line.Namespace) is not { } namespaceId || namespaceId.Revision is null
            || line.Resolve(namespaceId) is not { Entry: var entry }
            || entry.Arguments.All(argument => argument.Name != typing.Key))
        {
            this.completion = null;
            return;
        }
        string key = CompletionKey(this.session, this.source, line, namespaceId);
        CancellationTokenSource cancel = this.completing = new();
        Dictionary<string, string> entered = new(line.ArgumentValues(), StringComparer.Ordinal);
        entered.Remove(typing.Key);
        _ = this.CompleteAsync(sessionId, this.source, namespaceId, entry, typing, entered, key, cancel);
    }

    private async Task CompleteAsync(Guid sessionId, string? source, CommandNamespace namespaceId, CommandEntry entry, KeyValuePair<string, string> typing,
        IReadOnlyDictionary<string, string> entered, string key, CancellationTokenSource cancel)
    {
        string? note = null;
        (IReadOnlyList<string> Values, bool HasMore)? values = null;
        try
        {
            await Task.Delay(this.CompletionDelay, cancel.Token);
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            limit.CancelAfter(this.CompletionTimeout);
            try { values = await this.actions.Complete(sessionId, source, namespaceId.Id, namespaceId.Revision ?? string.Empty, entry.Id, typing.Key, typing.Value, entered, limit.Token); }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { note = "Completion took too long. Type the value."; }
        }
        catch (OperationCanceledException) { return; }
        catch (ObjectDisposedException) { return; }
        catch (Exception error) when (error is not OperationCanceledException) { note = $"Completion is unavailable: {error.Message} Type the value."; }
        Dispatcher.UIThread.Post(() =>
        {
            if (this.completing != cancel || cancel.IsCancellationRequested
                || ComposerCommandLine.Parse(this.draft) is not { } line
                || this.Find(line.Namespace) is not { } current || current.Revision is null
                || CompletionKey(this.session, this.source, line, current) != key) return;
            this.completion = values is { } completed ? (key, completed.Values, completed.HasMore) : null;
            this.completionNote = note;
            this.Render();
        });
    }

    private void UseCommand(CommandNamespace namespaceId) =>
        this.setDraft(namespaceId.BuiltIn ? "/" + namespaceId.Id : "/" + namespaceId.Id + " ");

    private void UseEntry(string namespaceId, CommandEntry entry) =>
        this.setDraft(string.Join(' ', ["/" + namespaceId, .. entry.Words]) + " ");

    private void UseArgument(CommandArgument argument)
    {
        string current = this.draft;
        this.setDraft((current.Length == 0 || char.IsWhiteSpace(current[^1]) ? current : current + " ") + argument.Name + "=");
    }

    private void UseValue(string value)
    {
        if (ComposerCommandLine.Parse(this.draft) is not { Typing: { } typing }) return;
        string current = this.draft;
        int start = current.LastIndexOf(typing.Key + "=", StringComparison.Ordinal);
        if (start < 0) return;
        this.setDraft(current[..start] + typing.Key + "=" + ComposerCommandLine.Quote(value) + " ");
        this.completion = null;
        this.completionNote = null;
    }

    private async Task ReviewOffered()
    {
        if (this.offer is not { Offer: { } offer } current) return;
        CommandReviewResult result = await this.actions.Review(offer);
        this.offer = result.Status switch
        {
            CommandReviewStatus.Applied => null,
            CommandReviewStatus.Conflict => current with
            {
                Conflict = true,
                DraftRevision = result.DraftRevision,
                Offer = current.Offer is { } prepared ? prepared with { DraftRevision = result.DraftRevision } : null,
            },
            _ => current with { Message = "The draft cannot be changed right now. Try again." },
        };
        this.Render();
    }

    private async Task ReplaceDraft()
    {
        if (this.offer is not { Conflict: true } current) return;
        this.offer = current with { Conflict = false };
        await this.ReviewOffered();
    }

    private async Task SendOfferedAsync()
    {
        if (this.offer is not { Offer: { } offer } current || offer.BlocksSend || current.Sending) return;
        this.offer = current with { Sending = true };
        this.Render();
        try
        {
            await this.actions.SendNow(offer);
            this.offer = null;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            this.offer = current with { Message = $"The prompt was not queued: {error.Message}" };
        }
        this.Render();
    }

    private async Task DismissOffered()
    {
        if (this.offer is not { } current) return;
        if (current.Offer is { } offer) await this.actions.Dismiss(offer);
        this.offer = null;
        this.Render();
    }

    private sealed record OfferedPrompt(Guid? Session, string? Source, CommandOffer? Offer, string? Message, long DraftRevision)
    {
        public bool Conflict { get; init; }
        public bool Sending { get; init; }
    }

    private sealed record MenuShown(Guid? Session, string? Source, string Draft, OfferedPrompt? Offer, CommandNamespace? Namespace,
        (string Key, IReadOnlyList<string> Values, bool HasMore)? Completion, string? Note, IReadOnlyList<CommandNamespace>? Namespaces,
        string? CatalogError);
}
