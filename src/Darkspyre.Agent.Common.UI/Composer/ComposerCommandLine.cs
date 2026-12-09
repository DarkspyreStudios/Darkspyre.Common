using System.Text;

using Darkspyre.Agent.Common.UI.Controls;

namespace Darkspyre.Agent.Common.UI.Composer;

/// <summary>
/// A draft that names a feature's composer namespace: <c>/namespace word… name=value…</c>. Words come first and choose
/// the entry; each later token is an argument. A value holding white space is written in double quotes, and a quote
/// inside one is written <c>\"</c>. An entry with a text argument takes the rest of the draft after its words as typed:
/// <c>/namespace word… free text</c>.
/// </summary>
/// <param name="Namespace">The namespace after the slash, as typed.</param>
/// <param name="Words">The words typed after the namespace, before the first argument.</param>
/// <param name="Arguments">Each argument token as name and value, in order. A later repeat of a name wins.</param>
/// <param name="Open">
/// True when the last token is still being typed: the draft does not end in white space after it. An open last word is
/// a prefix; an open last argument is a partial value.
/// </param>
public sealed record ComposerCommandLine(string Namespace, IReadOnlyList<string> Words,
    IReadOnlyList<KeyValuePair<string, string>> Arguments, bool Open)
{
    /// <summary>The draft after the namespace, as typed.</summary>
    public string Tail { get; init; } = string.Empty;

    /// <summary>The draft's command line, or null when the draft is not <c>/namespace</c> followed by white space.</summary>
    public static ComposerCommandLine? Parse(string draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (!draft.StartsWith('/')) return null;
        int end = 1;
        while (end < draft.Length && !char.IsWhiteSpace(draft[end])) end++;
        if (end == 1 || end == draft.Length) return null;
        List<string> words = [];
        List<KeyValuePair<string, string>> arguments = [];
        int position = end;
        bool open = false;
        while (true)
        {
            while (position < draft.Length && char.IsWhiteSpace(draft[position])) position++;
            if (position == draft.Length) { open = false; break; }
            StringBuilder token = new();
            bool quoted = false;
            int equals = -1;
            while (position < draft.Length && (quoted || !char.IsWhiteSpace(draft[position])))
            {
                char character = draft[position++];
                if (quoted && character == '\\' && position < draft.Length && draft[position] == '"') { token.Append('"'); position++; }
                else if (character == '"' && equals >= 0) quoted = !quoted;
                else
                {
                    if (character == '=' && equals < 0) equals = token.Length;
                    token.Append(character);
                }
            }
            string text = token.ToString();
            if (equals > 0) arguments.Add(new(text[..equals], text[(equals + 1)..]));
            else if (arguments.Count == 0) words.Add(text);
            else arguments.Add(new(text, string.Empty));
            if (position == draft.Length) { open = true; break; }
        }
        return new(draft[1..end], words, arguments, open) { Tail = draft[end..] };
    }

    /// <summary>The value to write for an argument: quoted when it holds white space, a quote, or is empty.</summary>
    public static string Quote(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Length > 0 && !value.Any(character => char.IsWhiteSpace(character) || character == '"') ? value
            : "\"" + value.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    }

    /// <summary>The arguments by name; a later repeat of a name wins.</summary>
    public IReadOnlyDictionary<string, string> ArgumentValues()
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        foreach ((string name, string value) in this.Arguments) values[name] = value;
        return values;
    }

    /// <summary>
    /// The entries the typed words lead to. Complete words must equal an entry's words, ignoring case. An open last
    /// word is a prefix, and only while no argument follows.
    /// </summary>
    public IReadOnlyList<CommandEntry> Matching(CommandNamespace source)
    {
        ArgumentNullException.ThrowIfNull(source);
        bool prefix = this.Open && this.Arguments.Count == 0;
        return [.. source.Entries.Where(entry =>
        {
            if (entry.Words.Count < this.Words.Count) return false;
            for (int index = 0; index < this.Words.Count; index++)
            {
                bool last = index == this.Words.Count - 1;
                if (last && prefix ? !entry.Words[index].StartsWith(this.Words[index], StringComparison.OrdinalIgnoreCase)
                    : !string.Equals(entry.Words[index], this.Words[index], StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        })];
    }

    /// <summary>
    /// The entry the draft runs and its arguments, or null. An entry without a text argument runs when its words equal
    /// the typed words, and takes the <c>name=value</c> arguments. An entry with a text argument runs when its words
    /// equal the first tokens of the draft, split on white space, and takes the rest of the draft, trimmed and with no
    /// quote or <c>name=value</c> processing, under the text argument's name. The entry with the most words wins.
    /// </summary>
    public (CommandEntry Entry, IReadOnlyDictionary<string, string> Arguments)? Resolve(CommandNamespace source)
    {
        ArgumentNullException.ThrowIfNull(source);
        List<(string Text, int End)> tokens = this.Tokens();
        CommandEntry? chosen = null;
        foreach (CommandEntry entry in source.Entries)
        {
            bool runs = entry.TextArgument is null
                ? entry.Words.Count == this.Words.Count && SameWords(entry.Words, this.Words)
                : entry.Words.Count <= tokens.Count && SameWords(entry.Words, [.. tokens.Take(entry.Words.Count).Select(token => token.Text)]);
            if (runs && (chosen is null || entry.Words.Count > chosen.Words.Count)) chosen = entry;
        }
        if (chosen is null) return null;
        if (chosen.TextArgument is not { } text) return (chosen, this.ArgumentValues());
        int start = chosen.Words.Count == 0 ? 0 : tokens[chosen.Words.Count - 1].End;
        return (chosen, new Dictionary<string, string>(StringComparer.Ordinal) { [text.Name] = this.Tail[start..].Trim() });
    }

    /// <summary>
    /// The entries with a text argument whose words the draft's first tokens equal, or, for the last token while it is
    /// being typed, begin with. They stay listed while the person types the free text.
    /// </summary>
    public IReadOnlyList<CommandEntry> TextEntries(CommandNamespace source)
    {
        ArgumentNullException.ThrowIfNull(source);
        List<(string Text, int End)> tokens = this.Tokens();
        return [.. source.Entries.Where(entry => entry.TextArgument is not null && Leads(entry.Words, tokens, this.Open))];
    }

    // The draft after the namespace split on white space, each token with the end of its position in Tail.
    private List<(string Text, int End)> Tokens()
    {
        List<(string Text, int End)> tokens = [];
        int position = 0;
        while (position < this.Tail.Length)
        {
            while (position < this.Tail.Length && char.IsWhiteSpace(this.Tail[position])) position++;
            int start = position;
            while (position < this.Tail.Length && !char.IsWhiteSpace(this.Tail[position])) position++;
            if (position > start) tokens.Add((this.Tail[start..position], position));
        }
        return tokens;
    }

    private static bool SameWords(IReadOnlyList<string> words, IReadOnlyList<string> typed) =>
        words.Zip(typed).All(pair => string.Equals(pair.First, pair.Second, StringComparison.OrdinalIgnoreCase));

    // Whether the typed tokens lead to the words: every word typed in full equals its token, and a last token still being
    // typed may be a prefix of its word. Tokens beyond the words are the free text.
    private static bool Leads(ShownList<string> words, List<(string Text, int End)> tokens, bool open)
    {
        for (int index = 0; index < words.Count && index < tokens.Count; index++)
        {
            bool typing = open && index == tokens.Count - 1;
            if (typing ? !words[index].StartsWith(tokens[index].Text, StringComparison.OrdinalIgnoreCase)
                : !string.Equals(words[index], tokens[index].Text, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    /// <summary>The argument whose value is being typed, with its partial value, or null.</summary>
    public KeyValuePair<string, string>? Typing => this.Open && this.Arguments.Count > 0 ? this.Arguments[^1] : null;
}