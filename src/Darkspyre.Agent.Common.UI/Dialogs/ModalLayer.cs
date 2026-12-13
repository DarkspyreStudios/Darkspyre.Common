using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Darkspyre.Agent.Common.UI.Controls;

namespace Darkspyre.Agent.Common.UI.Dialogs;

/// <summary>
/// The window's layer for sheets and confirmations, above the shell. Each open dialog shows over a backdrop; Escape or a
/// click on the backdrop dismisses the topmost one. The shell view places the layer; any view opens a dialog here. Each
/// dialog's view sits in its own <see cref="TextSelectionScope"/>, so a drag and Select All in it stay in the dialog.
/// Opening a dialog clears the window's selection, so no highlight of the text behind it draws over the dialog. Closing a
/// dialog that holds focus returns focus to the element focused before it opened (<see cref="FocusReturn"/>).
/// </summary>
public sealed class ModalLayer : Panel
{
    private const int CompletionCapacity = 16;

    private readonly List<(Border Backdrop, IModal Dialog, FocusReturn Returning)> open = [];
    private readonly List<ModalCompletion> completions = [];
    private long closes;

    /// <summary>Creates the layer, which takes no space and no input while no dialog is open.</summary>
    public ModalLayer()
    {
        this.IsHitTestVisible = false;
        this.Classes.Add("modal-layer");
    }

    /// <summary>Shows <paramref name="dialog"/> over everything opened before it, and clears the window's selection.</summary>
    public void Show(IModal dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        // Recorded before the dialog takes focus; a dialog over another records the element in the dialog below.
        FocusReturn returning = FocusReturn.Capture(this);
        // The window's adorner layer, which draws plain text's highlight, sits above this layer.
        if (TopLevel.GetTopLevel(this) is { } window) TextSelection.ClearWindow(window);
        // A dialog stays 24 px inside the window on every side; content that does not fit scrolls inside the dialog. A
        // layer that fills the window takes all of it. The backdrop's dimming brush comes from the modal-backdrop style; a
        // local brush here would override it.
        Border backdrop = new() { Padding = new Thickness(dialog.FillsWindow ? 0 : 24) };
        backdrop.Classes.Add("modal-backdrop");
        backdrop.PointerPressed += (_, args) =>
        {
            if (ReferenceEquals(args.Source, backdrop)) dialog.RequestDismiss();
        };
        Control content = dialog.View;
        content.HorizontalAlignment = dialog.FillsWindow ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        content.VerticalAlignment = dialog.FillsWindow ? VerticalAlignment.Stretch : VerticalAlignment.Center;
        // The scope has no background, so a press beside a centred dialog still reaches the backdrop.
        backdrop.Child = new TextSelectionScope { Child = content };
        // Subscribed before the backdrop joins the layer: on a layer already in a window, adding it attaches the view at once.
        content.AttachedToVisualTree += (_, _) => (content as InputElement)?.Focus();
        this.open.Add((backdrop, dialog, returning));
        this.Children.Add(backdrop);
        this.IsHitTestVisible = true;
    }

    /// <summary>
    /// Caps each open dialog's width at the room the layer leaves it, before the dialogs are measured. A dialog's size
    /// class sets an exact width, which Avalonia keeps even when the window is narrower; the cap narrows it to the layer
    /// less the backdrop's padding and the dialog's own margin.
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach ((Border backdrop, IModal dialog, _) in this.open)
        {
            if (dialog.FillsWindow) continue;
            Control view = dialog.View;
            double room = availableSize.Width - backdrop.Padding.Left - backdrop.Padding.Right - view.Margin.Left - view.Margin.Right;
            view.MaxWidth = Math.Max(0, room);
        }
        return base.MeasureOverride(availableSize);
    }

    /// <summary>
    /// The last 16 dialog closes in this window, oldest first. <see cref="ModalCompletion.Sequence"/> grows by one per close,
    /// so a reader that kept the newest sequence it saw finds every later close that is still in the ring. Read it on the UI thread.
    /// </summary>
    public IReadOnlyList<ModalCompletion> Completions => [.. this.completions];

    /// <summary>The backdrop of the topmost open dialog, or null when none is open.</summary>
    internal Control? TopDialog => this.open.Count > 0 ? this.open[^1].Backdrop : null;

    /// <summary>
    /// Removes <paramref name="dialog"/>; a dialog already gone is ignored. When focus was in the dialog or nowhere, it
    /// stays inside the dialog left on top: on the element the closing dialog recorded when that sits in the top dialog and
    /// can still take focus, otherwise on the top dialog's view. Only when no dialog remains does focus return to the
    /// element focused before the dialog opened, or to the window's fallback (<see cref="FocusReturn.SetFallback"/>).
    /// </summary>
    public void Close(IModal dialog)
    {
        int index = this.open.FindIndex(entry => ReferenceEquals(entry.Dialog, dialog));
        if (index < 0) return;
        (Border backdrop, _, FocusReturn returning) = this.open[index];
        // Recorded before the dialog leaves the tree, so a reader sees the close that happened inside one UI dispatch.
        this.completions.Add(new ModalCompletion(++this.closes, dialog.AutomationId, dialog.RecordedOutcome, Stopwatch.GetTimestamp()));
        if (this.completions.Count > CompletionCapacity) this.completions.RemoveAt(0);
        // Focus in the dialog, or nowhere, is the dialog's to hand back; focus the person moved elsewhere, including into the
        // top dialog when a dialog below it closes, stays.
        bool handsBack = FocusReturn.IsWithin(backdrop) || FocusReturn.IsNowhere(backdrop);
        this.Children.Remove(backdrop);
        this.open.RemoveAt(index);
        this.IsHitTestVisible = this.open.Count > 0;
        if (!handsBack) return;
        if (this.open.Count == 0)
        {
            returning.Restore(this);
            return;
        }
        // A dialog is still open, so typing must not reach the window behind it.
        (Border top, IModal topDialog, _) = this.open[^1];
        if (!returning.RestoreInside(top)) (topDialog.View as InputElement)?.Focus(NavigationMethod.Unspecified);
    }

    /// <summary>Dismisses the topmost dialog on Escape in <paramref name="window"/>. The application calls it once for its window.</summary>
    public void Attach(TopLevel window) => window.AddHandler(KeyDownEvent, (_, args) =>
    {
        if (args.Key != Key.Escape || this.open.Count == 0) return;
        this.open[^1].Dialog.RequestDismiss();
        args.Handled = true;
    }, RoutingStrategies.Tunnel);
}

/// <summary>A dialog the modal layer shows.</summary>
public interface IModal
{
    /// <summary>The dialog's view.</summary>
    Control View { get; }

    /// <summary>Asks the dialog to close unanswered, as Escape and a click outside do. It may refuse, such as for unsaved edits.</summary>
    void RequestDismiss();

    /// <summary>True for a layer that fills the window: no backdrop padding and no centring.</summary>
    bool FillsWindow => false;

    /// <summary>The dialog's automation id, or null.</summary>
    string? AutomationId => null;

    /// <summary>The outcome the dialog's owner recorded before closing it; <see cref="ModalOutcome.Dismissed"/> when it recorded none.</summary>
    ModalOutcome RecordedOutcome => ModalOutcome.Dismissed;
}

/// <summary>How a dialog's owner says it ended. Dismissed unless the owner recorded otherwise.</summary>
public enum ModalOutcome
{
    /// <summary>The dialog closed without the owner committing anything: Cancel, the close button, Escape or a click outside.</summary>
    Dismissed,

    /// <summary>The dialog's owner committed its change and then closed it.</summary>
    Saved,
}

/// <summary>One dialog close: its sequence number, its automation id, the outcome its owner recorded, and when.</summary>
/// <param name="Sequence">The close's number in this layer, counted from 1 and growing by one per close.</param>
/// <param name="AutomationId">The closed dialog's <see cref="IModal.AutomationId"/>, or null.</param>
/// <param name="Outcome">The closed dialog's <see cref="IModal.RecordedOutcome"/>.</param>
/// <param name="Timestamp"><see cref="Stopwatch.GetTimestamp"/> when the layer closed the dialog.</param>
public sealed record ModalCompletion(long Sequence, string? AutomationId, ModalOutcome Outcome, long Timestamp);
