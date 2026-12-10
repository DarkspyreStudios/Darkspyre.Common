using Avalonia;
using Avalonia.Platform.Storage;

using Darkspyre.Agent.Common.UI.Controls;
using Darkspyre.Agent.Common.UI.Transcript;

namespace Darkspyre.Agent.Common.UI.Composer;

/// <summary>The permission boundaries the composer offers, in the order they widen.</summary>
public enum PermissionLevel
{
    /// <summary>The agent reads, plans and uses the network but cannot write project files.</summary>
    ReadOnly,

    /// <summary>The agent writes in this session's Read/Write folders.</summary>
    Workspace,

    /// <summary>The agent writes anywhere on this computer.</summary>
    Full,
}

/// <summary>What the composer shows for the selected session.</summary>
/// <param name="SessionId">The selected session, or null.</param>
/// <param name="Draft">What has been typed.</param>
/// <param name="DraftRevision">The draft's current revision.</param>
/// <param name="Level">The session's permission level, or null without a session.</param>
/// <param name="Accepting">True while the input takes prompts.</param>
/// <param name="Editable">True while the session's settings may change.</param>
/// <param name="ProviderConfigured">True when the model's runtime applies its own permissions.</param>
/// <param name="Branch">The branch the session's folder is on, or null.</param>
/// <param name="Busy">True while a turn runs, when the go button stops it.</param>
/// <param name="CanSend">True while the draft can be sent.</param>
/// <param name="Chips">The draft's attachments, then the prepared prompt's.</param>
/// <param name="WorkspaceNote">Why the session's workspace is not ready, or null.</param>
/// <param name="AttachError">Why the last attachment could not be read, or null.</param>
/// <param name="CommandHelp">The command's message, or null.</param>
/// <param name="Suggestion">The reply the empty box offers, or null.</param>
public sealed record ComposerState(Guid? SessionId, string Draft, long DraftRevision, PermissionLevel? Level,
    bool Accepting, bool Editable, bool ProviderConfigured, string? Branch, bool Busy, bool CanSend,
    ShownList<ComposerChip> Chips, string? WorkspaceNote, string? AttachError, string? CommandHelp, string? Suggestion)
{
    /// <summary>The owner's source for the selected session, or null for a local session.</summary>
    public string? Source { get; init; }
}

/// <summary>One attachment chip: a draft attachment, or a prepared prompt's attachment.</summary>
/// <param name="Key">The chip's identity: the draft attachment's id, or the prepared attachment's position.</param>
/// <param name="Name">The attachment's display name.</param>
/// <param name="Preview">The attachment's presentation, or null.</param>
/// <param name="Tooltip">The attachment's tooltip, or null.</param>
public sealed record ComposerChip(string Key, string Name, TranscriptPreview? Preview, string? Tooltip);

/// <summary>The owner actions the composer calls.</summary>
/// <param name="DraftChanged">The draft text changed.</param>
/// <param name="Send">Sends the draft.</param>
/// <param name="Stop">Stops the running turn.</param>
/// <param name="SetLevel">Sets the session's permission level, or null when the action is unavailable.</param>
/// <param name="Attach">Opens the attachment picker, or null when the action is unavailable.</param>
/// <param name="Drop">Drops files onto the composer, or null when the action is unavailable.</param>
/// <param name="ReadPaste">Reads what a paste into the prompt box takes, or null when the action is unavailable.</param>
/// <param name="Paste">Handles pasted files and images, or null when the action is unavailable.</param>
/// <param name="RemoveChip">Removes the chip with this key, or null when the action is unavailable.</param>
/// <param name="OpenAccess">Opens the session's folder access surface, or null when the action is unavailable.</param>
/// <param name="Page">Scrolls the shown transcript a page; true for down.</param>
/// <param name="ClearCommand">Clears the captured session's command draft if its revision still matches.</param>
public sealed record ComposerActions(Func<string, Task> DraftChanged, Func<Task> Send, Func<Task> Stop,
    Func<PermissionLevel, Task>? SetLevel, Func<Task>? Attach, Func<IReadOnlyList<IStorageItem>, Task>? Drop,
    Func<Visual, Task<ClipboardPaste>>? ReadPaste, Func<ClipboardPaste, Task>? Paste, Func<string, Task>? RemoveChip,
    Func<Task>? OpenAccess, Action<bool> Page, Func<Guid, string?, long, Task> ClearCommand);
