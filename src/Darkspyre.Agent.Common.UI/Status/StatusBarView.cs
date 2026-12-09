using Avalonia.Controls;
using Avalonia.Layout;
using Darkspyre.Agent.Common.UI.Composition;
using Darkspyre.Agent.Common.UI.Controls;
using Darkspyre.Agent.Common.UI.Icons;

namespace Darkspyre.Agent.Common.UI.Status;

/// <summary>
/// The session status bar: message, tool-call and token counts, the selected account allowance, context capacity and
/// the conversation actions, on one line of icons.
/// </summary>
public sealed class StatusBarView : UserControl
{
    private readonly StatusBarActions actions;
    private readonly CountView messages = Count(AppIcons.Envelope);
    private readonly CountView tools = Count(AppIcons.Hammer);
    private readonly CountView tokens = Count(AppIcons.Coin);
    private readonly Button quota = new();
    private readonly QuotaRing ring = new();
    private readonly ProgressBar meter = new() { Minimum = 0, Maximum = 100, Width = 90, Height = 6, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border context;
    private readonly Button export;
    private readonly Button compact;
    private readonly Button panel;
    private readonly CompositionTarget indexing = new() { TargetName = "status-indexing" };
    private readonly CompositionTarget target;

    /// <summary>Creates the bar over the owner's actions.</summary>
    /// <param name="actions">The actions the controls call.</param>
    public StatusBarView(StatusBarActions actions)
    {
        this.actions = actions ?? throw new ArgumentNullException(nameof(actions));
        this.tokens.View.Classes.Add("statusbar-tokens");
        this.quota.Content = this.ring;
        this.quota.Classes.Add("ghost");
        this.quota.Classes.Add("xs");
        this.quota.Classes.Add("account-quota");
        this.quota.IsEnabled = false;
        this.quota.IsVisible = false;
        Avalonia.Automation.AutomationProperties.SetName(this.quota, "Account quota");
        this.export = Icon(AppIcons.Share, "Export conversation", "Save this conversation as markdown", this.actions.Export);
        this.compact = Icon(AppIcons.Compact, "Compact conversation", "Summarise the conversation to free context", this.actions.Compact);
        this.panel = Icon(AppIcons.BottomPanel, "Bottom panel", "Show or hide the bottom panel", this.actions.TogglePanel);
        this.meter.Classes.Add("meter");
        Avalonia.Automation.AutomationProperties.SetName(this.meter, "Context used");
        StackPanel stats = new() { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        stats.Classes.Add("statusbar-stats");
        stats.Children.Add(this.messages.View);
        stats.Children.Add(this.tools.View);
        stats.Children.Add(this.tokens.View);
        stats.Children.Add(this.quota);
        this.context = new Border { Child = this.meter, VerticalAlignment = VerticalAlignment.Center };
        this.context.Classes.Add("statusbar-meter");
        stats.Children.Add(this.context);
        StackPanel trailing = new() { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        this.indexing.Classes.Add("statusbar-indexing");
        trailing.Children.Add(this.indexing);
        trailing.Children.Add(this.export);
        trailing.Children.Add(this.compact);
        trailing.Children.Add(this.panel);
        DockPanel bar = new();
        DockPanel.SetDock(trailing, Dock.Right);
        bar.Children.Add(trailing);
        bar.Children.Add(stats);
        Border frame = new() { Child = bar };
        frame.Classes.Add("statusbar");
        Avalonia.Automation.AutomationProperties.SetName(frame, "Session status");
        this.target = new CompositionTarget { TargetName = "status-bar", Content = frame };
        this.Content = this.target;
    }

    /// <summary>The composition target the owner places with the session it shows.</summary>
    public CompositionTarget Target => this.target;

    /// <summary>Shows the supplied state, changing each control in place.</summary>
    public void Show(StatusBarState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        StatusBarView.ShowCount(this.messages, state.Messages);
        StatusBarView.ShowCount(this.tools, state.ToolCalls);
        StatusBarView.ShowCount(this.tokens, state.Tokens);
        ToolTip.SetTip(this.tokens.View, state.TokensTooltip ?? state.Tokens?.Detail ?? string.Empty);
        this.quota.IsVisible = state.Allowance is not null;
        this.quota.IsEnabled = state.Allowance is not null;
        if (state.Allowance is { } allowance)
        {
            this.ring.Show(allowance.Gauge, false, false);
            ToolTip.SetTip(this.quota, allowance.Tooltip);
        }
        this.context.IsVisible = state.ContextMeter is not null;
        this.meter.Value = state.ContextMeter ?? 0;
        this.meter.Classes.Set("updating", state.ContextUpdating);
        ToolTip.SetTip(this.context, state.ContextTooltip ?? string.Empty);
        this.export.IsEnabled = state.CanExport && this.actions.Export is not null;
        this.compact.IsEnabled = state.CanCompact && this.actions.Compact is not null;
        this.panel.IsVisible = this.actions.TogglePanel is not null;
        this.panel.IsEnabled = this.actions.TogglePanel is not null;
        this.indexing.IsVisible = this.actions.ShowsIndexingSlot;
    }

    private static CountView Count(IconSource icon)
    {
        TextBlock value = new() { VerticalAlignment = VerticalAlignment.Center };
        StackPanel count = new() { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        count.Classes.Add("statusbar-count");
        count.Children.Add(new Icon { Source = icon, Width = 13, Height = 13 });
        count.Children.Add(value);
        return new CountView(count, value);
    }

    private static void ShowCount(CountView count, StatusCount? shown)
    {
        count.View.IsVisible = shown is not null;
        count.Value.Text = shown?.Value ?? string.Empty;
        ToolTip.SetTip(count.View, shown?.Detail ?? string.Empty);
        Avalonia.Automation.AutomationProperties.SetName(count.View, shown?.Detail ?? string.Empty);
    }

    private static Button Icon(IconSource icon, string name, string tip, Func<Task>? click)
    {
        Button button = Forms.Button(name, "ghost", () => click?.Invoke() ?? Task.CompletedTask, ButtonSize.ExtraSmall);
        button.Content = new Icon { Source = icon, Width = 14, Height = 14 };
        button.Classes.Add("statusbar-icon");
        if (tip.Length > 0) ToolTip.SetTip(button, tip);
        Avalonia.Automation.AutomationProperties.SetName(button, name);
        return button;
    }

    private sealed record CountView(StackPanel View, TextBlock Value);
}