using Avalonia.Controls;
using Avalonia.Layout;
using Darkspyre.Agent.Common.UI.Composition;
using Darkspyre.Agent.Common.UI.Controls;
using Darkspyre.Agent.Common.UI.Errors;
using Darkspyre.Agent.Common.UI.Icons;

namespace Darkspyre.Agent.Common.UI.Composer;

/// <summary>
/// The model, thinking level and service tier chips, fed by the owner's neutral state. The model chip lists each
/// connection's section and its models; the other two chips list the choices the owner offers.
/// </summary>
public sealed class ModelChipsView : UserControl
{
    private readonly ModelChipsActions actions;
    private readonly AutoCompleteBox model;
    private readonly ComboBox thinking = new();
    private readonly ComboBox tier = new();
    private readonly Button release = new();
    private readonly CompositionTarget target;
    private ModelChipsState? shown;
    private string shownLabel = string.Empty;
    private bool syncing;

    /// <summary>Creates the chips over the owner's actions.</summary>
    /// <param name="automationPrefix">One or more characters of a-z that start the chips' automation ids, the same prefix the owner's <see cref="ComposerView"/> takes; the ids are <c>&lt;prefix&gt;.composer.model</c>, <c>.thinking</c> and <c>.tier</c>.</param>
    /// <param name="actions">The actions the controls call.</param>
    /// <exception cref="ArgumentException"><paramref name="automationPrefix"/> is empty or holds a character outside a-z.</exception>
    public ModelChipsView(string automationPrefix, ModelChipsActions actions)
    {
        string prefix = AutomationPrefix.Require(automationPrefix) + ".composer.";
        this.actions = actions ?? throw new ArgumentNullException(nameof(actions));
        this.model = ModelPicker.Picker(() => this.shownLabel);
        this.model.Classes.Add("model-chip");
        this.tier.Classes.Add("tier-chip");
        this.model.DropDownOpened += (_, _) =>
        {
            if (this.shown is { } current)
            {
                this.syncing = true;
                try { ModelPicker.Show(this.model, current.Sections, current.SelectedKey); }
                finally { this.syncing = false; }
            }
            _ = this.actions.OpenList();
        };
        this.model.DropDownClosed += (_, _) => this.actions.CloseList?.Invoke();
        this.model.SelectionChanged += (_, _) =>
        {
            if (!this.syncing && ModelPicker.Selected(this.model) is { } chosen) _ = this.actions.ChooseModel(chosen.Key);
        };
        this.thinking.SelectionChanged += (_, _) =>
        {
            if (!this.syncing && this.thinking.SelectedItem is ComboBoxItem { Tag: string level })
                _ = this.actions.SetLevel(level.Length == 0 ? null : level);
        };
        this.tier.SelectionChanged += (_, _) =>
        {
            // Auto is the account's own tier, so choosing it stores no tier.
            if (!this.syncing && this.tier.SelectedItem is ComboBoxItem { Tag: string value } && value.Length > 0)
                _ = this.actions.SetTier(value);
        };
        StackPanel chips = new() { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        chips.Classes.Add("model-controls");
        chips.Children.Add(new PickerChip(this.model, prefix + "model"));
        chips.Children.Add(new PickerChip(this.thinking, prefix + "thinking"));
        chips.Children.Add(new PickerChip(this.tier, prefix + "tier"));
        this.release.Classes.Add("chip");
        this.release.Classes.Add("model-release");
        this.release.Content = new Icon { Source = AppIcons.Close };
        ToolTip.SetTip(this.release, "Release only this session's reservation. Pins and active work remain.");
        this.release.Click += this.ReleaseAsync;
        chips.Children.Add(this.release);
        this.target = new CompositionTarget { TargetName = "model-controls", Content = chips };
        this.Content = this.target;
    }

    /// <summary>The composition target the owner places with the session it shows.</summary>
    public CompositionTarget Target => this.target;

    /// <summary>Shows the supplied state, changing each control in place.</summary>
    public void Show(ModelChipsState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        ModelChipsState? previous = this.shown;
        this.shown = state;
        this.release.IsVisible = state.Held == true;
        ToolTip.SetTip(this.release, "Release this session's reservation on " + state.Placeholder + ". Pins and active work remain.");
        bool models = previous?.Sections != state.Sections || previous?.SelectedKey != state.SelectedKey;
        if (models)
        {
            this.syncing = true;
            try { ModelPicker.Show(this.model, state.Sections, state.SelectedKey); }
            finally { this.syncing = false; }
        }
        this.shownLabel = state.Sections.SelectMany(section => section.Models).FirstOrDefault(row => row.Key == state.SelectedKey)?.Label ?? string.Empty;
        if (models && !this.model.IsKeyboardFocusWithin) this.model.Text = this.shownLabel;
        this.model.PlaceholderText = state.Placeholder;
        this.model.IsEnabled = !state.Locked;
        bool levels = previous?.Levels != state.Levels;
        if (levels)
        {
            this.thinking.Items.Clear();
            this.thinking.Items.Add(new ComboBoxItem { Content = "Provider default", Tag = string.Empty });
            foreach (ChoiceRow level in state.Levels) this.thinking.Items.Add(new ComboBoxItem { Content = level.Label, Tag = level.Value });
        }
        if (levels || previous?.Level != state.Level)
        {
            string value = state.Level ?? string.Empty;
            this.syncing = true;
            try { this.thinking.SelectedItem = this.thinking.Items.OfType<ComboBoxItem>().FirstOrDefault(item => (string)item.Tag! == value); }
            finally { this.syncing = false; }
        }
        this.thinking.IsEnabled = !state.Locked;
        this.tier.IsVisible = state.Tiers.Count > 0;
        bool tiers = previous?.Tiers != state.Tiers;
        if (tiers)
        {
            this.tier.Items.Clear();
            foreach (ChoiceRow offered in state.Tiers) this.tier.Items.Add(new ComboBoxItem { Content = offered.Label, Tag = offered.Value });
        }
        if (tiers || previous?.Tier != state.Tier)
        {
            string value = state.Tier ?? string.Empty;
            this.syncing = true;
            try { this.tier.SelectedItem = this.tier.Items.OfType<ComboBoxItem>().FirstOrDefault(item => (string)item.Tag! == value); }
            finally { this.syncing = false; }
        }
        this.tier.IsEnabled = !state.Busy;
    }

    private async void ReleaseAsync(object? sender, EventArgs e)
    {
        if (this.actions.Release is not { } release) return;
        this.release.IsEnabled = false;
        try { await release(); }
        catch (Exception error) when (error is not OperationCanceledException) { UiRegion.Report(this.release, error); }
        finally { this.release.IsEnabled = true; }
    }
}