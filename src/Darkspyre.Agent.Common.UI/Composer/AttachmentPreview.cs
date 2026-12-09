using Darkspyre.Agent.Common.UI.Icons;
using Darkspyre.Agent.Common.UI.Transcript;

namespace Darkspyre.Agent.Common.UI.Composer;

/// <summary>
/// One attachment's neutral presentation in the composer. An owner maps its retained or draft attachment to these
/// display fields; the record carries no source path, snapshot path or original bytes.
/// </summary>
/// <param name="Name">The attachment's display name.</param>
/// <param name="State">What the preview shows.</param>
/// <param name="DocumentIcon">The document's Common icon, or null for the default document icon.</param>
/// <param name="DocumentLabel">The accessible document kind.</param>
/// <param name="ImageKey">The immutable owner-bound image identity, or null when no image can be read.</param>
public sealed record AttachmentPreview(string Name, PreviewState State, IconSource? DocumentIcon,
    string DocumentLabel, object? ImageKey);
