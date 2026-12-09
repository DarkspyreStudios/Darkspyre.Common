using Darkspyre.Agent.Common.UI.Controls;

namespace Darkspyre.Agent.Common.UI.Composer;

/// <summary>One namespace the composer offers: its built-in commands or one feature's commands.</summary>
/// <param name="Id">The namespace after the slash, as the owner reads it.</param>
/// <param name="DisplayName">The name shown beside the namespace.</param>
/// <param name="BuiltIn">True when the client owner runs the namespace's entries itself.</param>
/// <param name="Revision">The namespace source's catalog revision, or null when its read failed.</param>
/// <param name="Entries">The namespace's entries, in the order to show them.</param>
/// <param name="Error">Why the read failed, or null.</param>
public sealed record CommandNamespace(string Id, string DisplayName, bool BuiltIn, string? Revision,
    ShownList<CommandEntry> Entries, string? Error);

/// <summary>One command entry in a namespace.</summary>
/// <param name="Id">The entry's namespace-local identity.</param>
/// <param name="Words">The words typed after the namespace, in order.</param>
/// <param name="Description">The entry's description, or null.</param>
/// <param name="Arguments">The entry's named arguments, in the order to offer them.</param>
/// <param name="TextArgument">The one argument that takes the rest of the line as typed, or null.</param>
public sealed record CommandEntry(string Id, ShownList<string> Words, string? Description,
    ShownList<CommandArgument> Arguments, CommandArgument? TextArgument);

/// <summary>One command argument descriptor.</summary>
/// <param name="Name">The argument's name.</param>
/// <param name="Description">The argument's description, or null.</param>
/// <param name="Required">True when the person must supply the argument.</param>
public sealed record CommandArgument(string Name, string? Description, bool Required);

/// <summary>A prompt a command prepared, offered for review or an immediate send.</summary>
/// <param name="Key">The offered prompt's identity while it is shown.</param>
/// <param name="Text">The prepared prompt's text.</param>
/// <param name="Attachments">The prepared prompt's attachments, in their held order.</param>
/// <param name="Source">What prepared the prompt, or null.</param>
/// <param name="Diagnostics">The prepared prompt's diagnostics, in the order to show them.</param>
/// <param name="BlocksSend">True when an immediate send is not allowed.</param>
/// <param name="DraftRevision">The draft revision captured when the command ran.</param>
public sealed record CommandOffer(string Key, string Text, ShownList<OfferAttachment> Attachments, string? Source,
    ShownList<string> Diagnostics, bool BlocksSend, long DraftRevision);

/// <summary>One attachment of a prepared prompt, identified by its position in the held prompt.</summary>
/// <param name="Index">The attachment's position in the held prompt.</param>
/// <param name="Name">The attachment's display name.</param>
public sealed record OfferAttachment(int Index, string Name);

/// <summary>The owner actions the command menu calls.</summary>
/// <param name="Read">Reads every offered namespace.</param>
/// <param name="Complete">Completes one argument value; namespace, revision, entry, argument, partial value and entered arguments.</param>
/// <param name="Run">Runs one entry; namespace, revision, entry, entered arguments and draft revision.</param>
/// <param name="RunBuiltIn">Runs one built-in command by its name.</param>
/// <param name="Review">Reviews an offered prompt into the draft.</param>
/// <param name="SendNow">Sends an offered prompt now.</param>
/// <param name="Dismiss">Dismisses an offered prompt.</param>
public sealed record CommandMenuActions(
    Func<CancellationToken, Task<IReadOnlyList<CommandNamespace>>> Read,
    Func<string, string, string, string, string, IReadOnlyDictionary<string, string>, CancellationToken,
        Task<(IReadOnlyList<string> Values, bool HasMore)>> Complete,
    Func<string, string, string, IReadOnlyDictionary<string, string>, long,
        Task<(string? Message, CommandOffer? Offer)>> Run,
    Func<string, Task<bool>> RunBuiltIn,
    Func<CommandOffer, Task> Review,
    Func<CommandOffer, Task> SendNow,
    Func<CommandOffer, Task> Dismiss);