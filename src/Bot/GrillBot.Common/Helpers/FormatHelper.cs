using GrillBot.Common.Managers.Localization;
using GrillBot.Core.Localization;

namespace GrillBot.Common.Helpers;

public class FormatHelper(ITextsManager _texts)
{
    public string FormatNumber(string id, string locale, long count)
    {
        var category = Locales.GetPluralCategory(locale, count);
        var text = _texts[$"{id}/{category}", locale];
        return string.Format(_texts.GetCulture(locale), text, count);
    }

    public string FormatBoolean(string id, string locale, bool value)
        => _texts[$"{id}/{value}", locale];
}
