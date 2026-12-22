using GrillBot.Core.Infrastructure.Auth;
using GrillBot.Contracts.Unverify.Events;
using GrillBot.Services.Common.Infrastructure.AsyncMessaging;
using UnverifyService.Core.Entity;

namespace UnverifyService.Handlers;

public class GuildUserLeftHandler(
    UnverifyContext dbContext,
    IServiceProvider serviceProvider
) : EventHandlerBaseWithDb<UnverifyContext>(dbContext, serviceProvider)
{
    public async Task HandleAsync(GuildUserLeftMessage message, CancellationToken cancellationToken)
    {
        var activeUnverifyQuery = DbContext.ActiveUnverifies.Where(o => o.LogItem.GuildId == message.GuildId && o.LogItem.ToUserId == message.UserId);
        var activeUnverify = await ContextHelper.ReadFirstOrDefaultEntityAsync(activeUnverifyQuery, cancellationToken);

        if (activeUnverify is not null)
        {
            DbContext.Remove(activeUnverify);
            await ContextHelper.SaveChangesAsync(cancellationToken);
        }

        await Publisher.PublishAsync(new RecalculateMetricsMessage());
    }
}
