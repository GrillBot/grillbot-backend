using GrillBot.Core.Services.Common.Exceptions;
using GrillBot.Core.Services.Common.Executor;
using UserManagementService;

namespace GrillBot.App.Actions.Commands.Birthday;

public class HaveBirthday(IServiceClientExecutor<IUserManagementServiceClient> _userManagementClient) : CommandAction
{
    public async Task<bool> ProcessAsync()
    {
        try
        {
            var userInfo = await _userManagementClient.ExecuteRequestAsync(
                async (client, ctx) => await client.GetUserInfoAsync(Context.User.Id, ctx.AuthorizationToken, ctx.CancellationToken),
                CancellationToken
            );

            return userInfo.HaveBirthday;
        }
        catch (ClientNotFoundException)
        {
            // UserManagementService knows nothing about the user, so there is no birth date either.
            return false;
        }
    }
}
