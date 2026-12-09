using GrillBot.Core.Localization;

namespace GrillBot.Core.Tests.Localization;

[TestClass]
public class LocalesTests
{
    [TestMethod]
    [DataRow(null, "en-US")]
    [DataRow("", "en-US")]
    [DataRow("  ", "en-US")]
    [DataRow("cs", "cs")]
    [DataRow("cs-CZ", "cs")]
    [DataRow("en-US", "en-US")]
    [DataRow("en-GB", "en-GB")]
    [DataRow("en-gb", "en-GB")]
    [DataRow("en-AU", "en-US")]
    [DataRow("en", "en-US")]
    [DataRow("pl", "pl")]
    [DataRow("pl-PL", "pl")]
    [DataRow("uk", "uk")]
    [DataRow("uk-UA", "uk")]
    [DataRow("ua", "uk")]
    [DataRow("UA", "uk")]
    [DataRow("ua-UA", "uk")]
    [DataRow("ru", "ru")]
    [DataRow("ru-RU", "ru")]
    [DataRow("de", "en-US")]
    [DataRow("pt-BR", "en-US")]
    public void Normalize(string? locale, string expected)
        => Assert.AreEqual(expected, Locales.Normalize(locale));

    [TestMethod]
    [DataRow("cs", true)]
    [DataRow("cs-CZ", true)]
    [DataRow("en-AU", true)]
    [DataRow("uk", true)]
    [DataRow("ua", true)]
    [DataRow("de", false)]
    [DataRow("", false)]
    [DataRow(null, false)]
    public void IsSupported(string? locale, bool expected)
        => Assert.AreEqual(expected, Locales.IsSupported(locale));

    [TestMethod]
    [DataRow("en-US", new[] { "en-US" })]
    [DataRow("de", new[] { "en-US" })]
    [DataRow("en-GB", new[] { "en-GB", "en-US" })]
    [DataRow("uk-UA", new[] { "uk", "en-US" })]
    [DataRow("cs", new[] { "cs", "en-US" })]
    public void GetFallbackChain(string locale, string[] expected)
        => CollectionAssert.AreEqual(expected, Locales.GetFallbackChain(locale).ToArray());

    [TestMethod]
    public void Supported_ContainsDefault()
        => CollectionAssert.Contains(Locales.Supported.ToList(), Locales.Default);

    private static readonly long[] _counts = [0, 1, 2, 4, 5, 11, 12, 14, 21, 22, 25, 101, 111, 112, 122];

    [TestMethod]
    [DataRow("cs", "MOFFMMMMMMMMMMM")]
    [DataRow("en-US", "MOMMMMMMMMMMMMM")]
    [DataRow("en-GB", "MOMMMMMMMMMMMMM")]
    [DataRow("de", "MOMMMMMMMMMMMMM")]
    [DataRow("pl", "MOFFMMMMMFMMMMF")]
    [DataRow("uk", "MOFFMMMMOFMOMMF")]
    [DataRow("ru", "MOFFMMMMOFMOMMF")]
    public void GetPluralCategory(string locale, string expected)
    {
        var actual = string.Concat(_counts.Select(n => Abbreviate(Locales.GetPluralCategory(locale, n))));
        Assert.AreEqual(expected, actual, $"Counts: {string.Join(", ", _counts)}");
    }

    [TestMethod]
    [DataRow("uk", -21L, PluralCategory.One)]
    [DataRow("pl", -3L, PluralCategory.Few)]
    [DataRow("cs", long.MinValue, PluralCategory.Many)]
    public void GetPluralCategory_Negative(string locale, long count, PluralCategory expected)
        => Assert.AreEqual(expected, Locales.GetPluralCategory(locale, count));

    private static char Abbreviate(PluralCategory category) => category switch
    {
        PluralCategory.One => 'O',
        PluralCategory.Few => 'F',
        _ => 'M'
    };
}
