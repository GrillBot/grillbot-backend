using GrillBot.Common.Managers.Localization;
using GrillBot.Contracts.UserManagement.Responses;

namespace GrillBot.App.Helpers;

/// <summary>
/// Formats the "who has a birthday today" message from the data UserManagementService returns.
/// Shared by the slash command, the V2 API and the daily job.
/// </summary>
public class BirthdayMessageHelper(
    ITextsManager _texts,
    IConfiguration _configuration
)
{
    public string Format(IReadOnlyList<TodayBirthdayUser> users, string language)
    {
        if (users.Count == 0)
            return string.Format(_texts["BirthdayModule/Info/NoOneHave", language], _configuration["Discord:Emotes:Sadge"]);

        var formatted = users
            .Select(o =>
                o.Age is null
                    ? string.Format(_texts["BirthdayModule/Info/Parts/WithoutYears", language], o.Mention, o.DisplayName)
                    : string.Format(_texts["BirthdayModule/Info/Parts/WithYears", language], o.Mention, o.DisplayName, o.Age.Value)
            ).ToList();

        var template = _texts[$"BirthdayModule/Info/Template/{(users.Count > 1 ? "MultipleForm" : "SingleForm")}", language];
        var hypers = _configuration["Discord:Emotes:Hypers"];

        if (users.Count == 1)
            return string.Format(template, formatted[0], hypers);

        var withoutLast = string.Join(", ", formatted.Take(formatted.Count - 1));
        return string.Format(template, withoutLast, formatted[^1], hypers);
    }
}
