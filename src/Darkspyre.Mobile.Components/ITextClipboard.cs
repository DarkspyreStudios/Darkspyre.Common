namespace Darkspyre.Mobile.Components;

/// <summary>Reads and writes plain text on the person's device clipboard.</summary>
public interface ITextClipboard
{
    /// <summary>Writes text to the device clipboard.</summary>
    Task WriteAsync(string text);

    /// <summary>Reads text from the device clipboard, or null when it has no text.</summary>
    Task<string?> ReadAsync();
}
