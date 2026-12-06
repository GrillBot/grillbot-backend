using Discord;

namespace GrillBot.Common.Helpers;

public static class EmbedHelper
{
    public static List<List<EmbedFieldBuilder>> SplitToPages(IReadOnlyList<EmbedFieldBuilder> fields, EmbedBuilder embed)
    {
        var embedClone = embed.Build().ToEmbedBuilder();
        var pages = new List<List<EmbedFieldBuilder>>();

        foreach (var field in fields)
        {
            embedClone.AddField(field);

            // The field doesn't fit on the current page: close the page without it and start a new page with it.
            // A field that is too long even on an empty page stays alone on its own page.
            if (embedClone.Length > EmbedBuilder.MaxEmbedLength && embedClone.Fields.Count > 1)
            {
                pages.Add(embedClone.Fields[..^1]);
                embedClone.Fields.Clear();
                embedClone.AddField(field);
            }

            if (embedClone.Fields.Count == EmbedBuilder.MaxFieldCount)
            {
                // Copy the fields, the builder keeps reusing its own list.
                pages.Add([.. embedClone.Fields]);
                embedClone.Fields.Clear();
            }
        }

        if (embedClone.Fields.Count > 0)
            pages.Add([.. embedClone.Fields]);
        return pages;
    }
}
