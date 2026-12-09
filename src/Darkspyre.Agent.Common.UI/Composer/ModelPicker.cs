using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Darkspyre.Agent.Common.UI.Controls;

namespace Darkspyre.Agent.Common.UI.Composer;

/// <summary>Builds the model picker: each connection's section header, then its model rows.</summary>
public static class ModelPicker
{
    /// <summary>
    /// The model picker's text box: it lists every line while its text is empty, filters as the person types, and writes
    /// only a model's name into its text. Focusing it, or pressing on it once a model is shown, clears the text and opens
    /// the list; leaving it or pressing Escape without a choice puts <paramref name="current"/> back.
    /// </summary>
    /// <param name="current">The name of the model the picker stands for, or empty when there is none.</param>
    public static AutoCompleteBox Picker(Func<string> current)
    {
        ArgumentNullException.ThrowIfNull(current);
        AutoCompleteBox box = new()
        {
            MinimumPrefixLength = 0,
            FilterMode = AutoCompleteFilterMode.Custom,
            ItemFilter = (typed, item) => item is ModelPickerItem line && line.Matches(typed),
            ItemSelector = (typed, item) => item is ModelPickerItem { Model: { Choosable: true } } line ? line.Model.Label : typed ?? string.Empty,
            ItemTemplate = new FuncDataTemplate<ModelPickerItem>((line, _) => line?.View()),
        };
        void Open()
        {
            if (box.IsDropDownOpen) return;
            box.Text = string.Empty;
            box.IsDropDownOpen = true;
        }
        void Restore()
        {
            // A chosen model's name is already in the text; anything else, a typed filter or a header, gives way to the current name.
            if (box.SelectedItem is not ModelPickerItem { Model: { Choosable: true } }) box.Text = current();
        }
        box.GotFocus += (_, _) => Open();
        // A model stays in focus after it is chosen, so a press on the text opens the list again; a press while the person
        // edits a filter only moves the caret.
        box.AddHandler(InputElement.PointerPressedEvent, (_, _) =>
        {
            if (!box.IsDropDownOpen && (string.IsNullOrEmpty(box.Text) || box.Text == current())) Open();
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        box.AddHandler(InputElement.KeyDownEvent, (_, args) =>
        {
            if (args.Key == Key.Escape) Restore();
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        box.LostFocus += (_, _) =>
        {
            if (!box.IsKeyboardFocusWithin) Restore();
        };
        return box;
    }

    /// <summary>Shows the sections and selects the model with the supplied key.</summary>
    /// <param name="box">The model picker to update.</param>
    /// <param name="sections">The sections and their model rows in display order.</param>
    /// <param name="selectedKey">The selected model's key, or null.</param>
    public static void Show(AutoCompleteBox box, ShownList<ModelSectionRow> sections, string? selectedKey)
    {
        ArgumentNullException.ThrowIfNull(box);
        List<ModelPickerItem> items = [];
        foreach (ModelSectionRow section in sections)
        {
            items.Add(new ModelPickerItem(section, null));
            foreach (ModelRow model in section.Models) items.Add(new ModelPickerItem(section, model));
        }
        box.ItemsSource = items;
        if (!box.IsKeyboardFocusWithin)
            box.SelectedItem = items.FirstOrDefault(item => item.Model is { Choosable: true } && item.Model.Key == selectedKey);
    }

    /// <summary>The selected model row, or null when the selection is absent or a section header.</summary>
    public static ModelRow? Selected(AutoCompleteBox box) =>
        box.SelectedItem is ModelPickerItem { Model: { Choosable: true } } line ? line.Model : null;
}

/// <summary>One line of the model picker: a section header or one of its model rows.</summary>
/// <param name="Section">The section the line belongs to.</param>
/// <param name="Model">The model row, or null for a section header.</param>
internal sealed record ModelPickerItem(ModelSectionRow Section, ModelRow? Model)
{
    /// <summary>The line's control: a section header with its note, or a model with its availability.</summary>
    public Control View()
    {
        if (this.Model is null)
        {
            StackPanel header = new() { Spacing = 2 };
            header.Classes.Add("model-section");
            TextBlock title = Forms.Text(this.Section.Title, "model-section-header");
            ToolTip.SetTip(title, this.Section.Tooltip);
            header.Children.Add(title);
            if (this.Section.Note is { } note) header.Children.Add(Forms.Text(note, "model-section-note"));
            return header;
        }
        Grid line = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        TextBlock name = new() { Text = this.Model.Label, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
        ToolTip.SetTip(name, this.Model.Label);
        line.Children.Add(name);
        if (this.Model.Availability is { } label)
        {
            TextBlock availability = Forms.Text(label, "model-availability");
            availability.Classes.Set("unavailable", this.Model.Unavailable);
            ToolTip.SetTip(availability, this.Model.Details);
            Grid.SetColumn(availability, 1);
            line.Children.Add(availability);
        }
        return line;
    }

    /// <summary>
    /// Empty text keeps every line. Otherwise a model stays when its name or its section's name contains the text,
    /// ignoring case; a header stays when its section's name or one of its models does.
    /// </summary>
    public bool Matches(string? typed)
    {
        if (string.IsNullOrEmpty(typed)) return true;
        if (this.Section.Title.Contains(typed, StringComparison.OrdinalIgnoreCase)) return true;
        return this.Model is null
            ? this.Section.Models.Any(model => model.Label.Contains(typed, StringComparison.OrdinalIgnoreCase))
            : this.Model.Label.Contains(typed, StringComparison.OrdinalIgnoreCase);
    }
}