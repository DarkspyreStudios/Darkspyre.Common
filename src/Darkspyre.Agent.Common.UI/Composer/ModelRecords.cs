using Darkspyre.Agent.Common.UI.Controls;

namespace Darkspyre.Agent.Common.UI.Composer;

/// <summary>One connection's section of the model list.</summary>
/// <param name="Key">The section's identity.</param>
/// <param name="Title">The section's display name.</param>
/// <param name="Note">Why the section is short of models, or null.</param>
/// <param name="Models">The section's model rows, in the order to show them.</param>
/// <param name="Tooltip">The section title's tooltip, or null.</param>
public sealed record ModelSectionRow(string Key, string Title, string? Note, ShownList<ModelRow> Models, string? Tooltip);

/// <summary>One model row in a section.</summary>
/// <param name="Key">The row's identity, which the owner maps to its route.</param>
/// <param name="Label">The model's display name.</param>
/// <param name="Availability">The model's availability label, or null.</param>
/// <param name="Details">The availability label's tooltip, or null.</param>
/// <param name="Unavailable">True when the model is reported unavailable.</param>
/// <param name="Choosable">True when the row can be selected.</param>
public sealed record ModelRow(string Key, string Label, string? Availability, string? Details, bool Unavailable, bool Choosable);

/// <summary>One bounded choice, such as a thinking level or service tier.</summary>
/// <param name="Value">The value the owner receives when the choice is made.</param>
/// <param name="Label">The text shown for the choice.</param>
public sealed record ChoiceRow(string Value, string Label);

/// <summary>A model's security-access choice as the chips show it.</summary>
/// <param name="Label">The provider's name for the level, such as "Daybreak".</param>
/// <param name="On">True when the session asks for it.</param>
/// <param name="Unavailable">Why it cannot be turned on, shown as the chip's tooltip; null when it can.</param>
public sealed record ModelChipsAccess(string Label, bool On, string? Unavailable)
{
    /// <summary>True when the chip is the lock button that opens enrollment, instead of the choice.</summary>
    public bool Enroll { get; init; }
}

/// <summary>What the model chips show.</summary>
/// <param name="Sections">The connection sections and their model rows.</param>
/// <param name="SelectedKey">The selected model row's key, or null.</param>
/// <param name="Placeholder">The model chip's text while no option is selected.</param>
/// <param name="Locked">True while the model and thinking level may not change.</param>
/// <param name="Busy">True while the service tier may not change.</param>
/// <param name="Levels">The thinking levels the model offers.</param>
/// <param name="Level">The chosen thinking level's value, or null for the provider default.</param>
/// <param name="Tiers">The service tiers the model offers.</param>
/// <param name="Tier">The chosen tier's value.</param>
/// <param name="Held">True when this caller holds the selected model's reservation, false when it does not, or null when unknown.</param>
public sealed record ModelChipsState(ShownList<ModelSectionRow> Sections, string? SelectedKey, string Placeholder,
    bool Locked, bool Busy, ShownList<ChoiceRow> Levels, string? Level, ShownList<ChoiceRow> Tiers, string? Tier, bool? Held)
{
    /// <summary>The security-access chip, or null to hide it.</summary>
    public ModelChipsAccess? Access { get; init; }
}

/// <summary>The owner actions the model chips call.</summary>
/// <param name="ChooseModel">Chooses the model row with this key.</param>
/// <param name="SetLevel">Sets the thinking level, or null for the provider default.</param>
/// <param name="SetTier">Sets the service tier, or null for the account's own tier.</param>
/// <param name="Release">Releases this caller's reservation, or null when the action is unavailable.</param>
/// <param name="OpenList">Requests a fresh model listing when the list opens.</param>
/// <param name="CloseList">Stops the owner's listing when the list closes, or null when none is running.</param>
public sealed record ModelChipsActions(Func<string, Task> ChooseModel, Func<string?, Task> SetLevel,
    Func<string?, Task> SetTier, Func<Task>? Release, Func<Task> OpenList, Action? CloseList)
{
    /// <summary>Turns the security-access level on or off, or null when the owner offers no choice.</summary>
    public Func<bool, Task>? SetAccess { get; init; }

    /// <summary>Opens the enrollment page in the person's browser, or null when the owner offers none.</summary>
    public Func<Task>? OpenEnrollment { get; init; }
}
