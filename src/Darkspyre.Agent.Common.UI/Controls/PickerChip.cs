using Avalonia;
using Avalonia.Controls;

namespace Darkspyre.Agent.Common.UI.Controls;

/// <summary>
/// The quiet chip a picker sits in on a bar, such as the composer's model, thinking and tier chips: it owns the chip's
/// padding, minimum height, corner, hover and focus fill, colours and font, and it centres its picker vertically. The
/// picker inside takes no frame, no padding and no chevron, so a bounded <see cref="ComboBox"/> and a filtering
/// <see cref="AutoCompleteBox"/> lay out the same way and their text shares one line.
/// </summary>
/// <remarks>
/// The picker keeps its own behaviour, class names and enabled state; the chip is as visible as its picker. The rules are the
/// <c>Border.picker-chip</c> styles in ControlStyles.axaml.
/// </remarks>
public sealed class PickerChip : Border
{
    /// <summary>Creates a chip around a bounded picker.</summary>
    /// <param name="picker">The picker the chip wraps.</param>
    /// <param name="automationId">The automation id, set on <paramref name="picker"/> and not on the chip.</param>
    public PickerChip(ComboBox picker, string automationId) : this((Control)picker, automationId)
    {
    }

    /// <summary>Creates a chip around a filtering picker.</summary>
    /// <param name="picker">The picker the chip wraps.</param>
    /// <param name="automationId">The automation id, set on <paramref name="picker"/> and not on the chip.</param>
    public PickerChip(AutoCompleteBox picker, string automationId) : this((Control)picker, automationId)
    {
    }

    /// <summary>The chip is styled as a <see cref="Border"/>, so the <c>Border.picker-chip</c> rules reach it.</summary>
    protected override Type StyleKeyOverride => typeof(Border);

    private PickerChip(Control picker, string automationId)
    {
        ArgumentNullException.ThrowIfNull(picker);
        ArgumentException.ThrowIfNullOrEmpty(automationId);
        Avalonia.Automation.AutomationProperties.SetAutomationId(picker, automationId);
        this.Classes.Add("picker-chip");
        this.Child = picker;
        this.Bind(IsVisibleProperty, picker.GetObservable(IsVisibleProperty));
    }
}