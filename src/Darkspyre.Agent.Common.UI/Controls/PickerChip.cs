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
    public PickerChip(ComboBox picker) : this((Control)picker)
    {
    }

    /// <summary>Creates a chip around a filtering picker.</summary>
    public PickerChip(AutoCompleteBox picker) : this((Control)picker)
    {
    }

    /// <summary>The chip is styled as a <see cref="Border"/>, so the <c>Border.picker-chip</c> rules reach it.</summary>
    protected override Type StyleKeyOverride => typeof(Border);

    private PickerChip(Control picker)
    {
        ArgumentNullException.ThrowIfNull(picker);
        this.Classes.Add("picker-chip");
        this.Child = picker;
        this.Bind(IsVisibleProperty, picker.GetObservable(IsVisibleProperty));
    }
}