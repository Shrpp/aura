namespace Aura;

/// <summary>
/// Compares names with what the user typed. It ignores case, accents and punctuation, and forgives
/// a few typing mistakes.
/// </summary>
internal static class NameMatch
{
    /// <summary>Added to the mistakes, so that what is well written always goes before.</summary>
    internal const int FirstRankWithMistakes = 4;

    private static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;
    private const CompareOptions Options =
        CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    /// <summary>"Beyoncé - Déjà Vu!" is "beyonce deja vu".</summary>
    internal static string Normalize(string text)
    {
        var clean = new StringBuilder(text.Length);
        foreach (char letter in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(letter))
                clean.Append(char.ToLowerInvariant(letter));
            // An apostrophe does not split a word, and accents are their own letter here.
            else if (
                letter is not ('\'' or '’')
                && char.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark
                && clean.Length > 0
                && clean[^1] != ' '
            )
                clean.Append(' ');
        }
        return clean.ToString().TrimEnd();
    }

    internal static string[] SplitWords(string text) =>
        Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Short words have too many neighbours to accept a mistake in them.</summary>
    internal static int GetAllowedMistakes(int length) =>
        length < 4 ? 0
        : length < 8 ? 1
        : 2;

    /// <summary>
    /// How well a name answers the text: 0 starts with it, 1 has a word that does, 2 contains it
    /// and 3 has every word somewhere, also in the detail. Null when it does not.
    /// </summary>
    internal static int? Rank(string name, string detail, string text)
    {
        int place = Compare.IndexOf(name, text, Options);
        if (place >= 0)
            return place == 0 ? 0
                : char.IsLetterOrDigit(name[place - 1]) ? 2
                : 1;
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(word =>
                Compare.IndexOf(name, word, Options) >= 0
                || Compare.IndexOf(detail, word, Options) >= 0
            )
            ? 3
            : null;
    }

    /// <summary>
    /// The same for a text with mistakes, from <see cref="FirstRankWithMistakes"/>. Every word that
    /// was typed has to be close to one of the name. The last one may be half written.
    /// </summary>
    internal static int? RankWithMistakes(string[] name, string[] typed)
    {
        int total = 0;
        for (int i = 0; i < typed.Length; i++)
        {
            int fewest = int.MaxValue;
            foreach (string word in name)
                fewest = Math.Min(
                    fewest,
                    CountMistakes(typed[i], word, mayBeUnfinished: i == typed.Length - 1)
                );
            if (fewest == int.MaxValue)
                return null;
            total += fewest;
        }
        return typed.Length == 0 ? null : FirstRankWithMistakes + total;
    }

    /// <returns>The largest number when there are too many.</returns>
    internal static int CountMistakes(string typed, string word, bool mayBeUnfinished)
    {
        if (mayBeUnfinished && word.StartsWith(typed, StringComparison.Ordinal))
            return 0;
        int allowed = GetAllowedMistakes(typed.Length);
        if (allowed == 0)
            return typed == word ? 0 : int.MaxValue;
        if (Math.Abs(typed.Length - word.Length) <= allowed)
        {
            int mistakes = NativeEngine.CountTypingMistakes(typed, word);
            if (mistakes >= 0 && mistakes <= allowed)
                return mistakes;
        }
        if (mayBeUnfinished && word.Length > typed.Length)
        {
            int mistakes = NativeEngine.CountTypingMistakes(typed, word.AsSpan(0, typed.Length));
            if (mistakes >= 0 && mistakes <= allowed)
                return mistakes;
        }
        return int.MaxValue;
    }

    /// <summary>
    /// The known name that the user surely meant, or null. It says nothing while the text can still
    /// become one of the names.
    /// </summary>
    internal static string Correct(string text, IReadOnlyDictionary<string, string> known)
    {
        string typed = Normalize(text);
        if (typed.Length < 5 || known.ContainsKey(typed))
            return null;
        string best = null;
        int fewest = GetAllowedMistakes(typed.Length) + 1;
        foreach (var (normalized, name) in known)
        {
            if (normalized.StartsWith(typed, StringComparison.Ordinal))
                return null;
            if (Math.Abs(normalized.Length - typed.Length) >= fewest)
                continue;
            int mistakes = NativeEngine.CountTypingMistakes(typed, normalized);
            if (mistakes < 0 || mistakes >= fewest)
                continue;
            fewest = mistakes;
            best = name;
        }
        return best;
    }
}
