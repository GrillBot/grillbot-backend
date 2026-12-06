namespace GrillBot.Contracts.UserManagement.Responses;

/// <summary>
/// A user who has a birthday today.
/// </summary>
/// <param name="UserId">The Discord ID of the user.</param>
/// <param name="Mention">The Discord mention of the user.</param>
/// <param name="DisplayName">The global display name of the user, or the username when it isn't set.</param>
/// <param name="Age">The age the user reaches today. Null when the user doesn't want their age presented.</param>
public record TodayBirthdayUser(
    string UserId,
    string Mention,
    string DisplayName,
    int? Age
);
