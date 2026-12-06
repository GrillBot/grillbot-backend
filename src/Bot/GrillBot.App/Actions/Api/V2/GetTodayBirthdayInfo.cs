using GrillBot.App.Helpers;
using GrillBot.Common.Models;
using GrillBot.Core.Infrastructure.Actions;
using GrillBot.Core.Services.Common.Executor;
using GrillBot.Data.Models.API;
using UserManagementService;

namespace GrillBot.App.Actions.Api.V2;

public class GetTodayBirthdayInfo(
    ApiRequestContext apiContext,
    IServiceClientExecutor<IUserManagementServiceClient> _userManagementClient,
    BirthdayMessageHelper _messageHelper
) : ApiAction(apiContext)
{
    public override async Task<ApiResult> ProcessAsync()
    {
        var users = await _userManagementClient.ExecuteRequestAsync(
            async (client, ctx) => await client.GetTodayBirthdaysAsync(ctx.AuthorizationToken, ctx.CancellationToken),
            CancellationToken
        );

        var message = _messageHelper.Format(users, ApiContext.Language);
        return ApiResult.Ok(new MessageResponse(message));
    }
}
