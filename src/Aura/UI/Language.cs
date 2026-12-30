namespace Aura;

/// <summary>Interface language. English is written in the code; Spanish is a table.</summary>
internal static class Language
{
    private static bool _isSpanish;

    /// <summary>Formats dates and numbers for the chosen language.</summary>
    internal static CultureInfo CurrentCulture { get; private set; } =
        CultureInfo.GetCultureInfo("en-US");

    /// <summary>"es", "en", or anything else to follow the language of Windows.</summary>
    internal static void SetLanguage(string code)
    {
        if (code is not ("es" or "en"))
            code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? "es" : "en";
        _isSpanish = code == "es";
        CurrentCulture = CultureInfo.GetCultureInfo(_isSpanish ? "es-ES" : "en-US");
    }

    /// <summary>Text in the current language. The English text itself is the key.</summary>
    internal static string Translate(string english) =>
        _isSpanish && SpanishTexts.All.TryGetValue(english, out string spanish) ? spanish : english;
}
