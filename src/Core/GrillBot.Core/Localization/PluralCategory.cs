namespace GrillBot.Core.Localization;

/// <summary>
/// The plural form a count takes in a sentence. Translation files carry one text per category
/// (<c>One</c>, <c>Few</c>, <c>Many</c>); languages with fewer forms repeat a text.
/// </summary>
public enum PluralCategory
{
    One,
    Few,
    Many
}
