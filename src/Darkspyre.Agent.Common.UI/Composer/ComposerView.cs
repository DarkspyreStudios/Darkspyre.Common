using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

using Darkspyre.Agent.Common.UI.Composition;
using Darkspyre.Agent.Common.UI.Controls;
using Darkspyre.Agent.Common.UI.Errors;
using Darkspyre.Agent.Common.UI.Icons;
using Darkspyre.Agent.Common.UI.Transcript;

namespace Darkspyre.Agent.Common.UI.Composer;

/// <summary>
/// What is about to be said, and everything that goes with saying it. The input stays live during a turn: Enter queues
/// the text to run when the turn ends. Shift+Enter starts a new line. Its controls are built once and change in place;
/// the chips are kept by attachment.
/// </summary>
/// <remarks>The view is fed by its owner. It reads no session, command source, catalog or persistence service itself.</remarks>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "A control is never disposed: the composer releases its draft images and file drops when it leaves its window.")]
public sealed class ComposerView : UserControl
{
    private const string Placeholder = "Type a prompt, or / for commands. During a turn it waits in the queue…";
    private const string ProviderPolicyText = "This model's runtime applies the permissions and background behavior configured "
        + "in its own settings. Darkspyre cannot hold it to Read only, Workspace access or Full access, or keep its background work off. "
        + "The project's instructions and AGENTS.md files reach it once, as a labelled user message at the start of a new conversation, "
        + "so they carry a user message's weight rather than a system instruction's.";
    private static readonly PermissionLevel[] Levels = [PermissionLevel.ReadOnly, PermissionLevel.Workspace, PermissionLevel.Full];

    private readonly string prefix;
    private readonly ComposerActions actions;
    private readonly Func<AttachmentPreviewImages>? imageFactory;
    private AttachmentPreviewImages? images;
    private readonly HashSet<(Guid Session, string? Source)> sending = [];
    private readonly CommandMenuView? menu;
    private readonly TextBox prompt = new()
    {
        AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxHeight = 240, PlaceholderText = Placeholder,
    };
    private readonly WrapPanel attachments = new() { ItemSpacing = 6, LineSpacing = 6 };
    private readonly StackPanel notes = new() { Spacing = 6 };
    private readonly TextBlock workspaceNote = Forms.Text(string.Empty, "workspace-note");
    private readonly TextBlock attachError = Forms.Text(string.Empty, "attach-error");
    private readonly TextBlock commandHelp = Forms.Text(string.Empty, "attach-error");
    private readonly TextBlock providerNote = Forms.Text(ProviderPolicyText, "note", "provider-policy");
    private readonly ComboBox permission = new();
    private readonly Button attach;
    private readonly Button access;
    private readonly StackPanel branch = new() { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock branchName = new();
    private readonly Button go;
    private readonly Icon send = new() { Source = AppIcons.Send, Width = 16, Height = 16 };
    private readonly Icon stop = new() { Source = AppIcons.Stop, Width = 16, Height = 16 };
    private readonly Border box = new();
    private readonly CompositionTarget target;
    private KeyedViews<string, ComposerChip, AttachmentChip> chips;
    private ComposerState state = new(null, string.Empty, 0, null, false, false, false, null, false, false, ShownList<ComposerChip>.Empty, null, null, null, null);
    private bool syncing;
    private bool stops;

    /// <summary>Creates the composer over its owner's actions and the images its chip previews lease from.</summary>
    /// <param name="automationPrefix">One or more characters of a-z that start every automation id in this view, such as "main"; the ids are <c>&lt;prefix&gt;.composer.input</c>, <c>.send</c>, <c>.stop</c>, <c>.attach</c> and <c>.access</c>.</param>
    /// <param name="actions">The owner's composer actions.</param>
    /// <param name="menuActions">The owner's command menu actions, or null when this composer shows no command menu.</param>
    /// <param name="images">Creates attachment images for each window attachment, or null when chips show no image.</param>
    /// <param name="modelChips">The owner's model controls, or null when none are shown.</param>
    /// <exception cref="ArgumentException"><paramref name="automationPrefix"/> is empty or holds a character outside a-z.</exception>
    public ComposerView(string automationPrefix, ComposerActions actions, CommandMenuActions? menuActions = null, Func<AttachmentPreviewImages>? images = null, Control? modelChips = null)
    {
        this.prefix = AutomationPrefix.Require(automationPrefix) + ".composer.";
        this.actions = actions;
        this.imageFactory = images;
        this.menu = menuActions is null ? null : new CommandMenuView(menuActions, this.SetDraft);
        this.chips = this.NewChips();
        ConversationText.In(this.prompt);
        this.prompt.Classes.Add("composer-prompt");
        Avalonia.Automation.AutomationProperties.SetAutomationId(this.prompt, this.prefix + "input");
        this.prompt.TextChanged += (_, _) =>
        {
            if (!this.syncing) this.SetDraft(this.prompt.Text ?? string.Empty);
        };
        this.prompt.AddHandler(KeyDownEvent, this.OnKeyDown, RoutingStrategies.Tunnel);
        this.prompt.AddHandler(TextBox.PastingFromClipboardEvent, (_, args) =>
        {
            args.Handled = true;
            _ = this.PasteAsync();
        });
        this.attachments.Classes.Add("attachments");
        this.notes.Children.Add(this.workspaceNote);
        this.notes.Children.Add(this.attachError);
        this.notes.Children.Add(this.commandHelp);
        this.notes.Children.Add(this.providerNote);
        this.permission.Classes.Add("permission-mode");
        this.permission.ItemsSource = Levels;
        this.permission.ItemTemplate = new FuncDataTemplate<PermissionLevel>((level, _) =>
        {
            StackPanel option = new() { Orientation = Orientation.Horizontal, Spacing = 7 };
            option.Classes.Add("permission-option");
            option.Children.Add(PermissionIcon(level));
            option.Children.Add(new TextBlock { Text = LevelName(level) });
            return option;
        });
        this.permission.SelectionBoxItemTemplate = new FuncDataTemplate<PermissionLevel>((level, _) => PermissionIcon(level));
        this.permission.SelectionChanged += (_, _) =>
        {
            if (!this.syncing && this.state.Level is { } current && this.permission.SelectedItem is PermissionLevel chosen && chosen != current)
                _ = this.actions.SetLevel?.Invoke(chosen) ?? Task.CompletedTask;
        };
        this.attach = IconButton(AppIcons.Attachment, "Attach a document or image", this.AttachAsync);
        Avalonia.Automation.AutomationProperties.SetAutomationId(this.attach, this.prefix + "attach");
        this.access = IconButton(AppIcons.Folder, "Folders this session may reach", this.OpenAccessAsync);
        this.branch.Classes.Add("branch");
        this.branch.Children.Add(new Icon { Source = AppIcons.Branch, Width = 11, Height = 11 });
        this.branch.Children.Add(this.branchName);
        ToolTip.SetTip(this.branch, "The branch this session's folder is on");
        this.go = Forms.Button("Send", "primary", this.SendOrStopAsync);
        this.go.Classes.Add("go");
        this.ShowGo(false);
        WrapPanel bar = new() { ItemSpacing = 7, LineSpacing = 4, VerticalAlignment = VerticalAlignment.Center };
        bar.Classes.Add("composer-bar");
        bar.Children.Add(new PickerChip(this.permission, this.prefix + "access"));
        bar.Children.Add(this.attach);
        bar.Children.Add(this.access);
        bar.Children.Add(this.branch);
        StackPanel trailing = new() { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        if (modelChips is not null) trailing.Children.Add(modelChips);
        trailing.Children.Add(this.go);
        DockPanel controls = new();
        DockPanel.SetDock(trailing, Dock.Right);
        controls.Children.Add(trailing);
        controls.Children.Add(bar);
        StackPanel layout = new() { Spacing = 8 };
        layout.Children.Add(this.attachments);
        layout.Children.Add(this.notes);
        if (this.menu is not null) layout.Children.Add(this.menu);
        layout.Children.Add(this.prompt);
        layout.Children.Add(controls);
        this.box.Child = layout;
        this.box.Classes.Add("composer");
        DragDrop.SetAllowDrop(this.box, true);
        this.box.AddHandler(DragDrop.DragOverEvent, (_, args) =>
        {
            if (!args.DataTransfer.Contains(DataFormat.File)) return;
            args.Handled = true;
            args.DragEffects = DragDropEffects.Copy;
            this.box.Classes.Add("composer-drop-target");
        });
        this.box.AddHandler(DragDrop.DragLeaveEvent, (_, _) => this.box.Classes.Remove("composer-drop-target"));
        this.box.AddHandler(DragDrop.DropEvent, (_, args) => _ = this.DropAsync(args));
        this.target = new CompositionTarget { TargetName = "composer", Content = this.box };
        this.target.Classes.Add("composer-container");
        this.Content = this.target;
    }

    /// <summary>The composer's owner-scoped composition target.</summary>
    public CompositionTarget Target => this.target;

    /// <summary>The prompt input, for the owner to restore focus when appropriate.</summary>
    public IInputElement Input => this.prompt;

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        this.images = this.imageFactory?.Invoke();
        this.attachments.Children.Clear();
        this.chips = this.NewChips();
        this.chips.Apply(this.attachments.Children, this.state.Chips);
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        this.attachments.Children.Clear();
        this.chips = this.NewChips();
        this.images?.Dispose();
        this.images = null;
    }

    /// <summary>Shows the owner's current composer state.</summary>
    /// <param name="shown">The state to draw.</param>
    public void Show(ComposerState shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        this.state = shown;
        this.syncing = true;
        try
        {
            if (this.prompt.Text != shown.Draft) this.prompt.Text = shown.Draft;
            this.permission.SelectedItem = shown.Level;
        }
        finally { this.syncing = false; }
        this.prompt.IsEnabled = shown.Accepting;
        this.prompt.PlaceholderText = shown.Suggestion ?? Placeholder;
        this.prompt.Classes.Set("suggestion", shown.Suggestion is not null);
        this.permission.IsEnabled = shown.Editable;
        this.permission.IsVisible = shown.SessionId is not null;
        string levelName = shown.Level is { } level ? LevelName(level) : "No session";
        ToolTip.SetTip(this.permission, shown.ProviderConfigured ? ProviderPolicyText : $"{levelName}: {(shown.Level is { } current ? What(current) : string.Empty)}");
        Avalonia.Automation.AutomationProperties.SetName(this.permission, $"Permission level: {levelName}");
        this.attach.IsEnabled = shown.SessionId is not null;
        this.access.IsEnabled = shown.Editable;
        this.branch.IsVisible = shown.Branch is not null;
        this.branchName.Text = shown.Branch;
        if (this.stops != shown.Busy) this.ShowGo(shown.Busy);
        this.go.IsEnabled = shown.Busy || shown.CanSend;
        this.chips.Apply(this.attachments.Children, shown.Chips);
        this.attachments.IsVisible = shown.Chips.Count > 0;
        Note(this.workspaceNote, shown.WorkspaceNote);
        Note(this.attachError, shown.AttachError);
        Note(this.commandHelp, shown.CommandHelp);
        this.providerNote.IsVisible = shown.ProviderConfigured;
        this.notes.IsVisible = this.notes.Children.Any(note => note.IsVisible);
        this.menu?.Show(shown);
    }

    private void OnKeyDown(object? sender, KeyEventArgs args)
    {
        switch (args.Key)
        {
            case Key.Tab when args.KeyModifiers == KeyModifiers.None && string.IsNullOrEmpty(this.prompt.Text)
                && this.state.Suggestion is { } offered:
                args.Handled = true;
                this.SetDraft(offered);
                this.prompt.CaretIndex = offered.Length;
                return;
            case Key.PageUp or Key.PageDown:
                args.Handled = true;
                this.actions.Page(args.Key == Key.PageDown);
                return;
            case Key.Enter when (args.KeyModifiers & KeyModifiers.Shift) == 0:
                args.Handled = true;
                _ = this.SendAsync();
                return;
        }
    }

    private void SetDraft(string value)
    {
        this.syncing = true;
        try
        {
            if (this.prompt.Text != value) this.prompt.Text = value;
        }
        finally { this.syncing = false; }
        this.state = this.state with { Draft = value, Suggestion = value.Length > 0 ? null : this.state.Suggestion };
        this.menu?.Show(this.state);
        _ = this.actions.DraftChanged(value);
    }

    private async Task SendOrStopAsync()
    {
        if (this.stops)
        {
            await this.actions.Stop();
            return;
        }
        await this.SendAsync();
    }

    private async Task SendAsync()
    {
        if (!this.state.CanSend || this.state.SessionId is not { } submittedSession) return;
        string? submittedSource = this.state.Source;
        long submittedRevision = this.state.DraftRevision;
        string submitted = this.prompt.Text ?? string.Empty;
        if (submitted.Trim().Length == 0 && this.state.Chips.Count == 0) return;
        if (!this.sending.Add((submittedSession, submittedSource))) return;
        try
        {
            if (this.menu is not null && submitted.Trim().StartsWith('/'))
            {
                (bool handled, bool clear) = await this.menu.RunAsync(submitted);
                if (handled)
                {
                    if (clear) await this.actions.ClearCommand(submittedSession, submittedSource, submittedRevision);
                    return;
                }
            }
        }
        finally { this.sending.Remove((submittedSession, submittedSource)); }
        if (this.state.SessionId == submittedSession && this.state.Source == submittedSource && this.state.DraftRevision == submittedRevision
            && (this.prompt.Text ?? string.Empty) == submitted) await this.actions.Send();
    }

    private async Task AttachAsync()
    {
        if (this.actions.Attach is { } attach) await attach();
    }

    private async Task OpenAccessAsync()
    {
        if (this.actions.OpenAccess is { } open) await open();
    }

    private async Task DropAsync(DragEventArgs args)
    {
        this.box.Classes.Remove("composer-drop-target");
        if (!args.DataTransfer.Contains(DataFormat.File) || this.actions.Drop is not { } drop) return;
        args.Handled = true;
        await drop(args.DataTransfer.TryGetFiles() ?? []);
    }

    private async Task PasteAsync()
    {
        if (this.actions.ReadPaste is not { } read || this.actions.Paste is not { } paste) return;
        try
        {
            ClipboardPaste pasted = await read(this.prompt);
            switch (pasted)
            {
                case ClipboardPaste.Text text:
                    this.prompt.SelectedText = text.Value;
                    break;
                case ClipboardPaste.Files:
                case ClipboardPaste.Image:
                    await paste(pasted);
                    break;
            }
        }
        catch (Exception error) when (error is not OperationCanceledException) { UiRegion.Report(this.prompt, error); }
    }

    private void ShowGo(bool busy)
    {
        this.stops = busy;
        string name = busy ? "Stop" : "Send";
        this.go.Content = busy ? this.stop : this.send;
        this.go.Classes.Set("stop", busy);
        ToolTip.SetTip(this.go, name);
        Avalonia.Automation.AutomationProperties.SetName(this.go, name);
        Avalonia.Automation.AutomationProperties.SetAutomationId(this.go, this.prefix + (busy ? "stop" : "send"));
    }

    private KeyedViews<string, ComposerChip, AttachmentChip> NewChips() =>
        new(chip => chip.Key, chip => new AttachmentChip(chip, this), (view, chip) => view.Show(chip));

    private static void Note(TextBlock note, string? text)
    {
        note.IsVisible = text is not null;
        note.Text = text;
    }

    private static Button IconButton(IconSource icon, string name, Func<Task> click)
    {
        Button button = Forms.Button(name, "ghost", click, ButtonSize.Small);
        button.Content = new Icon { Source = icon, Width = 16, Height = 16 };
        button.Classes.Add("icon");
        ToolTip.SetTip(button, name);
        Avalonia.Automation.AutomationProperties.SetName(button, name);
        return button;
    }

    private static Icon PermissionIcon(PermissionLevel level)
    {
        (IconSource icon, string kind) = level switch
        {
            PermissionLevel.ReadOnly => (AppIcons.ReadOnly, "readonly"),
            PermissionLevel.Workspace => (AppIcons.Workspace, "workspace"),
            _ => (AppIcons.FullAccess, "full"),
        };
        Icon mark = new() { Source = icon, Width = 15, Height = 15 };
        mark.Classes.Add("permission-icon");
        mark.Classes.Add(kind);
        return mark;
    }

    private static string LevelName(PermissionLevel level) => level switch
    {
        PermissionLevel.ReadOnly => "Read only",
        PermissionLevel.Workspace => "Workspace access",
        PermissionLevel.Full => "Full access",
        _ => "No session",
    };

    private static string What(PermissionLevel level) => level switch
    {
        PermissionLevel.ReadOnly => "Reads, plans and uses the network. It cannot write project files.",
        PermissionLevel.Workspace => "Writes in this session's Read/Write folders.",
        PermissionLevel.Full => "Writes anywhere on this computer.",
        _ => string.Empty,
    };

    private sealed class AttachmentChip : Border
    {
        protected override Type StyleKeyOverride => typeof(Border);

        private readonly ComposerView composer;
        private ComposerChip shown;

        internal AttachmentChip(ComposerChip chip, ComposerView composer)
        {
            this.composer = composer;
            this.shown = chip;
            this.Classes.Add("attachment");
            this.Child = this.Build(chip);
        }

        internal void Show(ComposerChip chip)
        {
            bool same = string.Equals(chip.Name, this.shown.Name, StringComparison.Ordinal)
                && string.Equals(chip.Tooltip, this.shown.Tooltip, StringComparison.Ordinal)
                && ReferenceEquals(chip.Preview, this.shown.Preview);
            this.shown = chip;
            if (!same) this.Child = this.Build(chip);
        }

        private StackPanel Build(ComposerChip chip)
        {
            StackPanel content = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
            if (chip.Preview is { } preview)
                content.Children.Add(new AttachmentPreviewView(preview, AttachmentPreviewSize.Thumbnail, this.composer.images, showName: false));
            TextBlock label = new() { Text = chip.Name, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            label.Classes.Add("attachment-name");
            content.Children.Add(label);
            Button close = Forms.Button("×", "ghost", () => this.composer.actions.RemoveChip?.Invoke(chip.Key) ?? Task.CompletedTask, ButtonSize.ExtraSmall);
            Avalonia.Automation.AutomationProperties.SetName(close, $"Remove {chip.Name}");
            ToolTip.SetTip(close, "Remove");
            content.Children.Add(close);
            ToolTip.SetTip(this, chip.Tooltip);
            return content;
        }
    }
}
