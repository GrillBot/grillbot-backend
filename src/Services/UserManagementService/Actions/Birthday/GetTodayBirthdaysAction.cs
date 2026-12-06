using Discord;
using GrillBot.Contracts.UserManagement.Responses;
using GrillBot.Core.Extensions;
using GrillBot.Core.Infrastructure.Actions;
using GrillBot.Core.Managers.Performance;
using GrillBot.Services.Common.Discord;
using GrillBot.Services.Common.Infrastructure.Api;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Core.Entity;

namespace UserManagementService.Actions.Birthday;

/// <summary>
/// Users who have a birthday today (UTC). Returns only what a birthday wish needs, never the birth date.
/// </summary>
/// <remarks>
/// The Discord client exists only when ConnectionStrings:BotToken is set. Without it (local development),
/// users are returned with a plain mention and their ID as the display name.
/// </remarks>
public class GetTodayBirthdaysAction(
    ICounterManager counterManager,
    UserManagementContext dbContext,
    IServiceProvider _serviceProvider
) : ApiAction<UserManagementContext>(counterManager, dbContext)
{
    public override async Task<ApiResult> ProcessAsync()
    {
        if (!CurrentUser.IsLogged)
            return new ApiResult(StatusCodes.Status403Forbidden, new { Message = "User is not logged. Missing Authorization token" });

        var today = DateTime.UtcNow.ToDateOnly();
        var query = DbContext.GlobalUsers.AsNoTracking()
            .Where(o => o.Birthday != null && o.Birthday.Value.Month == today.Month && o.Birthday.Value.Day == today.Day);

        var users = await ContextHelper.ReadEntitiesAsync(query, CancellationToken);
        var discordManager = _serviceProvider.GetService<DiscordManager>();
        var result = new List<TodayBirthdayUser>();

        foreach (var user in users)
        {
            if (discordManager is null)
            {
                result.Add(new TodayBirthdayUser(user.UserId.ToString(), MentionUtils.MentionUser(user.UserId), user.UserId.ToString(), user.ComputeAge(today)));
                continue;
            }

            // A user Discord no longer knows (deleted account, ban) gets no wish.
            var discordUser = await discordManager.GetUserAsync(user.UserId, CancellationToken);
            if (discordUser is null)
                continue;

            result.Add(new TodayBirthdayUser(
                user.UserId.ToString(),
                discordUser.Mention,
                discordUser.GlobalName ?? discordUser.Username,
                user.ComputeAge(today)
            ));
        }

        return ApiResult.Ok(result);
    }
}
