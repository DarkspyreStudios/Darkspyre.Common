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
/// <param name="SessionId">The session for which the command prepared the prompt.</param>
/// <param name="Key">The offered prompt's identity while it is shown.</param>
/// <param name="Text">The prepared prompt's text.</param>
/// <param name="Attachments">The prepared prompt's attachments, in their held order.</param>
/// <param name="Source">What prepared the prompt, or null.</param>
/// <param name="Diagnostics">The prepared prompt's diagnostics, in the order to show them.</param>
/// <param name="BlocksSend">True when an immediate send is not allowed.</param>
/// <param name="DraftRevision">The draft revision captured when the command ran.</param>
public sealed record CommandOffer(Guid SessionId, string Key, string Text, ShownList<OfferAttachment> Attachments, string? Source,
    ShownList<OfferDiagnostic> Diagnostics, bool BlocksSend, long DraftRevision);

/// <summary>One diagnostic accompanying a prepared prompt.</summary>
/// <param name="Message">The diagnostic text.</param>
/// <param name="Blocking">True when the diagnostic blocks sending.</param>
public sealed record OfferDiagnostic(string Message, bool Blocking);

/// <summary>One attachment of a prepared prompt, identified by its position in the held prompt.</summary>
/// <param name="Index">The attachment's position in the held prompt.</param>
/// <param name="Name">The attachment's display name.</param>
public sealed record OfferAttachment(int Index, string Name);

/// <summary>The owner actions the command menu calls.</summary>
/// <param name="Read">Reads every offered namespace.</param>
/// <param name="Complete">Completes one argument value; namespace, revision, entry, argument, partial value and entered arguments.</param>
/// <param name="Run">Runs one entry with its session, namespace, revision, arguments, draft revision and trimmed typed line.</param>
/// <param name="RunBuiltIn">Runs one built-in command by its name.</param>
/// <param name="Review">Reviews an offered prompt into the draft and reports whether it applied, conflicted or is unavailable.</param>
/// <param name="SendNow">Sends an offered prompt now.</param>
/// <param name="Dismiss">Dismisses an offered prompt.</param>
/// <param name="Say">Shows one message in the owner's surface.</param>
public sealed record CommandMenuActions(
    Func<Guid, string?, CancellationToken, Task<IReadOnlyList<CommandNamespace>>> Read,
    Func<Guid, string?, string, string, string, string, string, IReadOnlyDictionary<string, string>, CancellationToken,
        Task<(IReadOnlyList<string> Values, bool HasMore)>> Complete,
    Func<Guid, string?, string, string, string, IReadOnlyDictionary<string, string>, long, string,
        Task<(string? Message, CommandOffer? Offer)>> Run,
    Func<Guid, string?, string, Task<bool>> RunBuiltIn,
    Func<CommandOffer, Task<CommandReviewResult>> Review,
    Func<CommandOffer, Task> SendNow,
    Func<CommandOffer, Task> Dismiss,
    Action<string> Say);

/// <summary>What Review did: Applied, or Conflict with the draft's current revision, or Unavailable.</summary>
/// <param name="Status">What Review did.</param>
/// <param name="DraftRevision">The draft's current revision when Review finished.</param>
public sealed record CommandReviewResult(CommandReviewStatus Status, long DraftRevision);

/// <summary>The outcomes of reviewing an offered prompt into the draft.</summary>
public enum CommandReviewStatus
{
    /// <summary>The draft took the offered prompt.</summary>
    Applied,

    /// <summary>The draft changed while the prompt was prepared.</summary>
    Conflict,

    /// <summary>The draft cannot be changed right now.</summary>
    Unavailable,
}