using System.Text.RegularExpressions;

namespace Darkspyre.Common.Markdown;

/// <summary>
/// Links every Markdown link whose target is a file path, relative or absolute, and nothing else: no plain text, no
/// code span and no URI with a scheme. The remote transcript uses it because only the remote Harness can tell whether
/// the file exists.
/// </summary>
/// <remarks>
/// A Markdown link with such a target stays a link; the client asks its Harness what the path names. Plain text and
/// code spans are never linked, so a typed path stays text, and every scheme other than an http, https or mailto
/// address the safety layer already checks draws as text.
/// </remarks>
public sealed partial class MarkdownFileTargets : IMarkdownLinkSource
{
    /// <summary>The one instance; it holds no state.</summary>
    public static MarkdownFileTargets Instance { get; } = new();

    private MarkdownFileTargets()
    {
    }

    /// <summary>Returns no spans: plain text is never linked.</summary>
    public IReadOnlyList<MarkdownLinkSpan> Find(string text) => [];

    /// <summary>True for a non-empty target with no URI scheme of two or more characters, such as <c>tmp/a.md</c>,
    /// <c>../a.md</c>, <c>/etc/hosts</c> or <c>C:\a.md</c>.</summary>
    /// <gotcha>A single-letter drive prefix such as <c>C:</c> is one character short of the refused scheme pattern,
    /// so a Windows path draws as a link; its Destination's own path rules decide what it names.</gotcha>
    public bool Accepts(string target) => target.Length != 0 && !MarkdownSafety.IsWebTarget(target) && !HasUriScheme().IsMatch(target);

    /// <summary>False: code spans stay text.</summary>
    public bool LinksCodeSpans => false;

    /// <summary>Never raised.</summary>
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    // A URI scheme as RFC 3986 defines it: a letter, one or more scheme characters, then a colon. Refusing it keeps
    // javascript:, file: and data: inert; a lone drive letter is too short to match and stays a path.
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.-]+:")]
    private static partial Regex HasUriScheme();
}
