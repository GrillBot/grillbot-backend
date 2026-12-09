namespace GrillBot.Core.Localization;

/// <summary>
/// The locales GrillBot has translations for, and the rules for mapping any locale string
/// (a Discord <c>UserLocale</c>, an API header, a stored value) onto one of them.
/// </summary>
/// <remarks>
/// Keep <see cref="Supported"/> in sync with the translation files in
/// <c>src/Bot/GrillBot.Data/Resources/Localization</c> and with <c>build/check-texts.py</c>.
/// </remarks>
public static class Locales
{
    public const string Default = "en-US";

    public const string Czech = "cs";
    public const string EnglishUs = "en-US";
    public const string EnglishGb = "en-GB";
    public const string Polish = "pl";
    public const string Ukrainian = "uk";
    public const string Russian = "ru";

    public static IReadOnlyList<string> Supported { get; } = [Czech, EnglishUs, EnglishGb, Polish, Ukrainian, Russian];

    private static readonly char[] _localeSeparators = ['-', '_'];

    // Country codes people commonly write instead of the ISO 639-1 language code. Discord, .NET
    // and Humanizer all use "uk" for Ukrainian ("ua" is the country), so "uk" stays canonical.
    private static readonly Dictionary<string, string> _languageAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ua"] = Ukrainian
    };

    /// <summary>
    /// Maps any locale string onto a supported locale. Region variants map onto their language
    /// (<c>cs-CZ</c> → <c>cs</c>, <c>uk-UA</c> → <c>uk</c>), unknown English variants onto
    /// <c>en-US</c>, and anything else, including null or empty, onto <see cref="Default"/>.
    /// </summary>
    public static string Normalize(string? locale)
        => TryNormalize(locale, out var normalized) ? normalized : Default;

    /// <summary>
    /// Checks whether the locale is supported, either exactly or as a region variant of a
    /// supported language.
    /// </summary>
    public static bool IsSupported(string? locale)
        => TryNormalize(locale, out _);

    private static bool TryNormalize(string? locale, out string normalized)
    {
        normalized = Default;
        if (string.IsNullOrWhiteSpace(locale))
            return false;

        locale = locale.Trim();
        var language = locale.Split(_localeSeparators)[0];
        if (_languageAliases.TryGetValue(language, out var alias))
            language = alias;

        var match = FindSupported(locale) ?? FindSupported(language);
        if (match is null && string.Equals(language, "en", StringComparison.OrdinalIgnoreCase))
            match = EnglishUs;

        if (match is null)
            return false;

        normalized = match;
        return true;
    }

    private static string? FindSupported(string value)
        => Supported.FirstOrDefault(supported => string.Equals(supported, value, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The locales to try, in order, when looking up a text for the given locale: the
    /// normalized locale first, then <see cref="Default"/>.
    /// </summary>
    public static IReadOnlyList<string> GetFallbackChain(string? locale)
    {
        var normalized = Normalize(locale);
        return normalized == Default ? [Default] : [normalized, Default];
    }

    /// <summary>
    /// Selects the plural form of a whole number for the locale, following the CLDR integer
    /// rules of each supported language.
    /// </summary>
    public static PluralCategory GetPluralCategory(string? locale, long count)
    {
        var n = count == long.MinValue ? long.MaxValue : Math.Abs(count);

        return Normalize(locale) switch
        {
            Czech => GetCzechPluralCategory(n),
            Polish => GetPolishPluralCategory(n),
            Ukrainian or Russian => GetEastSlavicPluralCategory(n),
            _ => GetEnglishPluralCategory(n)
        };
    }

    private static PluralCategory GetCzechPluralCategory(long n) => n switch
    {
        1 => PluralCategory.One,
        >= 2 and <= 4 => PluralCategory.Few,
        _ => PluralCategory.Many
    };

    private static PluralCategory GetPolishPluralCategory(long n)
    {
        if (n == 1)
            return PluralCategory.One;

        return IsSlavicFew(n) ? PluralCategory.Few : PluralCategory.Many;
    }

    private static PluralCategory GetEastSlavicPluralCategory(long n)
    {
        if (n % 10 == 1 && n % 100 != 11)
            return PluralCategory.One;

        return IsSlavicFew(n) ? PluralCategory.Few : PluralCategory.Many;
    }

    private static PluralCategory GetEnglishPluralCategory(long n)
        => n == 1 ? PluralCategory.One : PluralCategory.Many;

    // 2-4, 22-24, 32-34, ... but not 12-14 (Polish, Ukrainian, Russian).
    private static bool IsSlavicFew(long n)
        => n % 10 is >= 2 and <= 4 && n % 100 is not (>= 12 and <= 14);
}
