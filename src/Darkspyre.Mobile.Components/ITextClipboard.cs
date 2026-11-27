namespace Darkspyre.Mobile.Components;

/// <summary>The device's plain-text clipboard, accessed only for the person's copy or paste action.</summary>
/// <remarks>Native refusal or unavailability throws to the caller. Implementations never log clipboard contents.</remarks>
public interface ITextClipboard
{
    /// <summary>Replaces the clipboard text, completing only after the native write succeeds.</summary>
    Task WriteAsync(string text);

    /// <summary>Reads text, or null when the clipboard has no text. Empty text remains empty.</summary>
    Task<string?> ReadAsync();
}
