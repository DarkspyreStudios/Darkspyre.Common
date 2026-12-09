namespace Darkspyre.Agent.Common.UI.Status;

/// <summary>One formatted status count and the detail its tooltip and accessible name carry.</summary>
/// <param name="Value">The abbreviated value shown beside the icon.</param>
/// <param name="Detail">The full detail shown in the tooltip and accessible name.</param>
public sealed record StatusCount(string Value, string Detail);

/// <summary>What the session status bar shows.</summary>
/// <param name="Messages">The session's message count, or null when unavailable.</param>
/// <param name="ToolCalls">The session's tool-call count, or null when unavailable.</param>
/// <param name="Tokens">The session's token total, or null when unavailable.</param>
/// <param name="TokensTooltip">The token total's full detail, or null.</param>
/// <param name="ContextMeter">The context used as a whole percentage, or null when no meter is shown.</param>
/// <param name="ContextUpdating">True while the context reading updates.</param>
/// <param name="ContextTooltip">The context meter's tooltip, or null.</param>
/// <param name="Allowance">The selected account's allowance, or null when there is none to show.</param>
/// <param name="CanExport">True while the conversation can be exported.</param>
/// <param name="CanCompact">True while the conversation can be compacted.</param>
public sealed record StatusBarState(StatusCount? Messages, StatusCount? ToolCalls, StatusCount? Tokens,
    string? TokensTooltip, int? ContextMeter, bool ContextUpdating, string? ContextTooltip, AllowanceState? Allowance,
    bool CanExport, bool CanCompact);

/// <summary>The account allowance gauge's state.</summary>
/// <param name="Gauge">The fraction of the allowance used, from zero through one, or null when unknown.</param>
/// <param name="Tooltip">The allowance's tooltip.</param>
public sealed record AllowanceState(double? Gauge, string Tooltip);

/// <summary>The owner actions the status bar calls.</summary>
/// <param name="Export">Exports the conversation, or null when unavailable.</param>
/// <param name="Compact">Compacts the conversation, or null when unavailable.</param>
/// <param name="TogglePanel">Shows or hides the bottom panel; null hides the control.</param>
/// <param name="ShowsIndexingSlot">True while the plugin indexing slot is shown.</param>
public sealed record StatusBarActions(Func<Task>? Export, Func<Task>? Compact,
    Func<Task>? TogglePanel, bool ShowsIndexingSlot);