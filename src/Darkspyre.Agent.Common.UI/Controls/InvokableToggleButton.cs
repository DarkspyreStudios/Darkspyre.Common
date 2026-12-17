using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls.Primitives;

namespace Darkspyre.Agent.Common.UI.Controls;

/// <summary>A toggle button whose automation peer also invokes the same path as a click.</summary>
public sealed class InvokableToggleButton : ToggleButton
{
    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(ToggleButton);

    internal void InvokeClick() => this.OnClick();

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new InvokableToggleButtonPeer(this);

    private sealed class InvokableToggleButtonPeer(InvokableToggleButton button) : ToggleButtonAutomationPeer(button), IInvokeProvider
    {
        public void Invoke()
        {
            this.EnsureEnabled();
            button.InvokeClick();
        }
    }
}
