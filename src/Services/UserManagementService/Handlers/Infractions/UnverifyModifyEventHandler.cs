using GrillBot.Core.Infrastructure.Auth;
using GrillBot.Contracts.UserManagement.Events;
using UserManagementService.Core.Entity;

namespace UserManagementService.Handlers.Infractions;

public class UnverifyModifyEventHandler(
    UserManagementContext dbContext,
    IServiceProvider serviceProvider
) : BaseInfractionHandler(dbContext, serviceProvider)
{
    public async Task HandleAsync(UnverifyModifyPayload message, CancellationToken cancellationToken)
    {
        var item = await ContextHelper.ReadFirstOrDefaultEntityAsync(
            DbContext.Unverifies.Where(o => o.LogSetId == message.LogSetId),
            cancellationToken
        );

        if (item is null)
            return;

        if (message.NewEndUtc.HasValue)
            item.ValidTo = message.NewEndUtc.Value.ToUniversalTime();

        await SaveEntityAsync(item, cancellationToken);
    }
}
