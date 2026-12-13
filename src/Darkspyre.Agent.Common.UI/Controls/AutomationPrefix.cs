namespace Darkspyre.Agent.Common.UI.Controls;

/// <summary>The prefix a shared view starts every automation id with, so two surfaces that show the same view never share an id.</summary>
internal static class AutomationPrefix
{
    /// <summary>Returns <paramref name="prefix"/> when it is one or more characters of a-z.</summary>
    /// <exception cref="ArgumentException">The prefix is null, empty or holds any other character.</exception>
    internal static string Require(string prefix)
    {
        if (string.IsNullOrEmpty(prefix) || !prefix.All(character => character is >= 'a' and <= 'z'))
            throw new ArgumentException("An automation prefix is one or more characters of a-z.", nameof(prefix));
        return prefix;
    }
}
