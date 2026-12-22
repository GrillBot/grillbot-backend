using GrillBot.Contracts.AuditLog.Enums;
using GrillBot.Contracts.Unverify.Events;
using GrillBot.Contracts.AuditLog.Events.Create;
using GrillBot.Core.Infrastructure.Actions;
using GrillBot.Services.Common.Infrastructure.Api;
using GrillBot.Services.Common.Infrastructure.AsyncMessaging;
using UnverifyService.Core.Entity;
using GrillBot.Contracts.Unverify.Requests.Users;


namespace UnverifyService.Actions.Users;

public class ModifyUserAction(
    IServiceProvider serviceProvider,
    MessageOutbox<UnverifyContext> _outbox
) : ApiAction<UnverifyContext>(serviceProvider)
{
    public override async Task<ApiResult> ProcessAsync()
    {
        if (!CurrentUser.IsLogged)
            return new ApiResult(StatusCodes.Status403Forbidden, new { Message = "User is not logged. Missing Authorization token" });

        var userId = GetParameter<ulong>(0);
        var request = GetParameter<ModifyUserRequest>(1);

        var userQuery = ContextHelper.DbContext.Users.Where(o => o.Id == userId);
        var userEntity = await ContextHelper.ReadFirstOrDefaultEntityAsync(userQuery, CancellationToken);

        if (userEntity is null)
        {
            userEntity = new User
            {
                Id = userId
            };

            await ContextHelper.DbContext.AddAsync(userEntity);
        }

        var oldSelfUnverifyTime = userEntity.SelfUnverifyMinimalTime;
        userEntity.SelfUnverifyMinimalTime = request.SelfUnverifyMinimalTime;
        userEntity.IsBotAdmin = request.IsBotAdmin;

        await _outbox.SaveAndPublishAsync(async () =>
        {
            var changedRows = await ContextHelper.SaveChangesAsync(CancellationToken);
            return changedRows == 0 ? [] : [CreateAuditLogMessage(userEntity, oldSelfUnverifyTime), new RecalculateMetricsMessage()];
        }, CancellationToken);

        return ApiResult.Ok();
    }

    private CreateItemsMessage CreateAuditLogMessage(User userEntity, TimeSpan? oldSelfUnverifyTime)
    {
        var logRequest = new LogRequest(LogType.MemberUpdated, DateTime.UtcNow, null, CurrentUser.Id)
        {
            MemberUpdated = new MemberUpdatedRequest
            {
                SelfUnverifyMinimalTime = new DiffRequest<string?>
                {
                    After = userEntity.SelfUnverifyMinimalTime?.ToString("c"),
                    Before = oldSelfUnverifyTime?.ToString("c")
                },
                UserId = userEntity.Id.ToString()
            }
        };

        return new CreateItemsMessage(logRequest);
    }
}
