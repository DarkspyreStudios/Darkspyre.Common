using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace Darkspyre.Agent.Common.UI.Composer;

/// <summary>What a paste into an attachment surface takes, in the settled order: files when the clipboard holds files;
/// else text when it holds text; else an image when it holds one; else nothing.</summary>
/// <remarks>Files come before text because a file manager also puts a copied file's name on the clipboard as text.</remarks>
public abstract record ClipboardPaste
{
    /// <summary>Files copied in the file manager, in their copied order.</summary>
    /// <param name="Items">The copied files and folders.</param>
    public sealed record Files(IReadOnlyList<IStorageItem> Items) : ClipboardPaste;

    /// <summary>Text, which pastes as text.</summary>
    /// <param name="Value">The clipboard's text.</param>
    public sealed record Text(string Value) : ClipboardPaste;

    /// <summary>An image with no file behind it, such as a screenshot.</summary>
    /// <param name="Bitmap">The image.</param>
    public sealed record Image(Bitmap Bitmap) : ClipboardPaste;

    /// <summary>Nothing a paste can use.</summary>
    public sealed record None : ClipboardPaste;
}
