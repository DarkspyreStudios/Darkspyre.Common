using System.Diagnostics;
using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Darkspyre.Agent.Common.UI.Controls;

namespace Darkspyre.Agent.Common.UI.Transcript;

/// <summary>One owner's transcript list, selection, scrolling and lazy image leases.</summary>
public sealed class TranscriptPane
{
    private const string HiddenStatus = "hidden";
    private readonly TextBlock older = Forms.Text("Loading earlier turns", "transcript-older-loading");
    private readonly TranscriptContext context;
    private readonly TranscriptActions actions;
    private readonly Action<TranscriptAnchor?> scrolled;
    private readonly Func<CancellationToken, Task<bool>> loadOlder;
    private readonly Action release;
    private readonly TranscriptAnchor? start;
    private readonly NewestButton newest;
    private bool showArmed;

    /// <summary>Creates a transcript pane with owner-provided state, zoom and operations.</summary>
    /// <param name="automationPrefix">One or more characters of a-z that start every automation id in this pane, such as "main". The pane's root id is <c>&lt;prefix&gt;.transcript.&lt;sessionId&gt;</c>, so the panes one host keeps never share an id.</param>
    /// <param name="sessionId">The owner's session identity.</param>
    /// <param name="context">The owner's transcript context.</param>
    /// <param name="actions">The owner's row actions.</param>
    /// <param name="start">The anchor the pane is placed at first, or null for the newest message.</param>
    /// <param name="scrolled">Told the anchor when the person scrolls.</param>
    /// <param name="loadOlder">Loads older turns.</param>
    /// <param name="release">Told when the pane releases its older turns.</param>
    /// <param name="zoom">The transcript zoom.</param>
    /// <exception cref="ArgumentException"><paramref name="automationPrefix"/> is empty or holds a character outside a-z.</exception>
    public TranscriptPane(string automationPrefix, Guid sessionId, TranscriptContext context, TranscriptActions actions, TranscriptAnchor? start,
        Action<TranscriptAnchor?> scrolled, Func<CancellationToken, Task<bool>> loadOlder, Action release, ZoomScale zoom)
    {
        this.AutomationId = string.Create(CultureInfo.InvariantCulture, $"{AutomationPrefix.Require(automationPrefix)}.transcript.{sessionId:D}");
        this.SessionId = sessionId;
        this.context = context;
        this.actions = actions;
        this.start = start;
        this.scrolled = scrolled;
        this.loadOlder = async cancellationToken =>
        {
            try { return await loadOlder(cancellationToken); }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                await context.Warn($"Earlier transcript turns could not be loaded. {error.Message}");
                return false;
            }
        };
        this.release = release;
        this.List = new TranscriptList(this.AutomationId, context, actions);
        this.older.IsVisible = false;
        StackPanel content = new();
        content.Classes.Add("transcript-messages");
        content.Children.Add(this.older);
        content.Children.Add(this.List);
        ScrollViewer pane = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Content = content };
        TextSelectionScope selection = new() { Child = pane };
        this.newest = new NewestButton(() => this.Scroll!.Latest());
        this.Scroll = new TranscriptScroll(pane, this.newest, selection);
        Grid layers = new();
        layers.Children.Add(selection);
        layers.Children.Add(this.newest);
        this.View = new ZoomHost(zoom) { Child = layers };
        AutomationProperties.SetAutomationId(this.View, this.AutomationId);
        // A pane starts shown, so its first layout is its first show; it reads hidden until that layout.
        AutomationProperties.SetItemStatus(this.View, HiddenStatus);
        this.ArmShow();
    }

    /// <summary>The owner's session identity.</summary>
    public Guid SessionId { get; }
    /// <summary>The pane's automation id, <c>&lt;prefix&gt;.transcript.&lt;sessionId&gt;</c>, which is also the id of <see cref="View"/>.</summary>
    public string AutomationId { get; }
    /// <summary>The pane's root control.</summary>
    public Control View { get; }
    /// <summary>The shared transcript rows.</summary>
    public TranscriptList List { get; }
    /// <summary>The pane's scroll controller.</summary>
    public TranscriptScroll Scroll { get; }
    /// <summary>Shows or hides the pane without detaching it.</summary>
    /// <remarks>
    /// Showing a hidden pane arms one show: the pane's first layout after it records the time and sets the root's item status to
    /// <c>shown at:&lt;Stopwatch timestamp&gt;</c>. Hiding it sets the status to <c>hidden</c>. Placing the pane and rendering rows
    /// never move the recorded time.
    /// </remarks>
    public bool Shown
    {
        get => this.View.IsVisible;
        set
        {
            bool was = this.View.IsVisible;
            this.View.IsVisible = value;
            if (value == was) return;
            if (value) this.ArmShow();
            else this.Hide();
        }
    }
    /// <summary>Whether the conversation is working.</summary>
    public bool Working { set => this.newest.Working = value; }
    /// <summary>Whether the older-turn loading line is shown.</summary>
    public bool LoadingOlder { set => this.older.IsVisible = value; }
    /// <summary>Scrolls up one visible page without moving keyboard focus.</summary>
    public void PageUp() => this.Scroll.Page(down: false);
    /// <summary>Scrolls down one visible page without moving keyboard focus.</summary>
    public void PageDown() => this.Scroll.Page(down: true);
    /// <summary>Places the pane at its initial anchor or newest message.</summary>
    public void Place() => this.Scroll.Attach(this.List, this.SessionId.ToString("D"), this.start, this.scrolled, this.loadOlder, this.release);

    /// <summary>Releases the pane's existing row edits, scrolling and image leases.</summary>
    public void Release()
    {
        this.List.ReleaseRows();
        if (this.actions.CancelEdit is { } cancel)
            foreach (TranscriptRow row in this.List.Rows)
                if (row is { Editing: { } editing, Waiting: { } waiting }) _ = CancelAsync(this.context, cancel, waiting.PromptId, editing.Handle);
        this.Scroll.Detach();
        this.context.Images.Dispose();
    }

    private void ArmShow()
    {
        if (this.showArmed) return;
        this.showArmed = true;
        this.View.LayoutUpdated += this.OnLayoutUpdated;
    }

    private void Hide()
    {
        this.Disarm();
        AutomationProperties.SetItemStatus(this.View, HiddenStatus);
    }

    private void Disarm()
    {
        if (!this.showArmed) return;
        this.showArmed = false;
        this.View.LayoutUpdated -= this.OnLayoutUpdated;
    }

    // The first layout of a shown pane, while one show is armed, is when the pane appeared.
    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (!this.View.IsEffectivelyVisible) return;
        long at = Stopwatch.GetTimestamp();
        this.Disarm();
        AutomationProperties.SetItemStatus(this.View, string.Create(CultureInfo.InvariantCulture, $"shown at:{at}"));
    }

    internal static async Task CancelAsync(TranscriptContext context, Func<Guid, object?, Task> cancel, Guid promptId, object? handle)
    {
        try { await cancel(promptId, handle); }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            await context.Warn($"The edit of a queued message could not be cancelled. {error.Message}");
        }
    }
}
