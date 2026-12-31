namespace Aura;

/// <summary>Interface language. English is written in the code; the others are tables.</summary>
internal static class Language
{
    /// <summary>Every language with its own name, so that anyone can find theirs.</summary>
    internal static readonly (string Name, string Code)[] Languages =
    [
        ("English", "en"),
        ("Español", "es"),
        ("Português", "pt"),
        ("Français", "fr"),
        ("Deutsch", "de"),
        ("Italiano", "it"),
    ];

    /// <summary>The language that Aura takes when it follows Windows.</summary>
    internal static string WindowsLanguageName
    {
        get
        {
            string code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            int index = Array.FindIndex(Languages, language => language.Code == code);
            return Languages[Math.Max(0, index)].Name;
        }
    }

    private static Dictionary<string, string> _texts;

    /// <summary>Formats dates and numbers for the chosen language.</summary>
    internal static CultureInfo CurrentCulture { get; private set; } =
        CultureInfo.GetCultureInfo("en-US");

    /// <summary>A code of the list, or anything else to follow the language of Windows.</summary>
    internal static void SetLanguage(string code)
    {
        bool IsKnown() => Array.Exists(Languages, language => language.Code == code);
        if (!IsKnown())
            code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        if (!IsKnown())
            code = "en";
        _texts = GetTexts(code);
        CurrentCulture = CultureInfo.GetCultureInfo(
            code switch
            {
                "en" => "en-US",
                "pt" => "pt-BR",
                _ => code + "-" + code.ToUpperInvariant(),
            }
        );
    }

    /// <summary>Null for English. Only the chosen table is loaded.</summary>
    internal static Dictionary<string, string> GetTexts(string code) =>
        code switch
        {
            "es" => SpanishTexts.All,
            "pt" => PortugueseTexts.All,
            "fr" => FrenchTexts.All,
            "de" => GermanTexts.All,
            "it" => ItalianTexts.All,
            _ => null,
        };

    /// <summary>Text in the current language. The English text itself is the key.</summary>
    internal static string Translate(string english) =>
        _texts != null && _texts.TryGetValue(english, out string translated) ? translated : english;
}
