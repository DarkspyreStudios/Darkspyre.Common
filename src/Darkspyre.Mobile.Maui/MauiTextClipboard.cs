using Darkspyre.Mobile.Components;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace Darkspyre.Mobile.Maui;

/// <summary>Accesses the device's plain-text clipboard through MAUI on the main thread.</summary>
public sealed class MauiTextClipboard : ITextClipboard
{
    /// <inheritdoc />
    public Task WriteAsync(string text) =>
        MainThread.InvokeOnMainThreadAsync(() => Clipboard.Default.SetTextAsync(text));

    /// <inheritdoc />
    public Task<string?> ReadAsync() =>
        MainThread.InvokeOnMainThreadAsync(() => Clipboard.Default.GetTextAsync());
}
