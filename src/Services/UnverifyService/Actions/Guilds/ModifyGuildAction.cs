using GrillBot.Core.Extensions;
using GrillBot.Contracts.Unverify.Events;
using GrillBot.Core.Infrastructure.Actions;
using GrillBot.Services.Common.Infrastructure.Api;
using GrillBot.Services.Common.Infrastructure.AsyncMessaging;
using UnverifyService.Core.Entity;
using GrillBot.Contracts.Unverify.Responses.Guilds;


namespace UnverifyService.Actions.Guilds;

public class ModifyGuildAction(
    IServiceProvider serviceProvider,
    MessageOutbox<UnverifyContext> _outbox
) : ApiAction<GetGuildInfoAction, UnverifyContext>(serviceProvider)
{
    public override async Task<ApiResult> ProcessAsync()
    {
        var guildId = GetParameter<ulong>(0);
        var request = GetParameter<ModifyGuildRequest>(1);

        var guildQuery = DbContext.Guilds.Where(o => o.GuildId == guildId);
        var guildEntity = await ContextHelper.ReadFirstOrDefaultEntityAsync(guildQuery, CancellationToken);

        if (guildEntity is null)
        {
            guildEntity = new Guild
            {
                GuildId = guildId
            };

            await DbContext.AddAsync(guildEntity, CancellationToken);
        }

        guildEntity.MuteRoleId = request.MuteRoleId.ToUlong();
        await _outbox.SaveAndPublishAsync(async () =>
        {
            await ContextHelper.SaveChangesAsync(CancellationToken);
            return [new RecalculateMetricsMessage()];
        }, CancellationToken);


        return await ExecuteParentAction([guildId]);
    }
}
