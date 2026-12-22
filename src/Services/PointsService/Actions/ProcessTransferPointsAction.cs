using GrillBot.Core.Infrastructure.Actions;
using GrillBot.Core.Managers.Performance;
using GrillBot.Services.Common.Infrastructure.AsyncMessaging;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using PointsService.Core;
using PointsService.Core.Entity;
using GrillBot.Contracts.Points;
using GrillBot.Contracts.Points.Events;
using Wolverine;


namespace PointsService.Actions;

public class ProcessTransferPointsAction(
    ICounterManager counterManager,
    PointsServiceContext dbContext,
    IMessageBus publisher,
    MessageOutbox<PointsServiceContext> _outbox
) : ApiAction(counterManager, dbContext, publisher)
{
    public override async Task<ApiResult> ProcessAsync()
    {
        var request = (TransferPointsRequest)Parameters[0]!;

        var validationErrors = await ValidateRequestAsync(request);
        if (validationErrors is not null)
            return new ApiResult(StatusCodes.Status400BadRequest, validationErrors);

        // Both sides of the transfer, or neither.
        await _outbox.SaveAndPublishAsync(() => Task.FromResult<IReadOnlyCollection<object>>(
        [
            new CreateTransactionAdminPayload(request.GuildId, request.FromUserId, -request.Amount),
            new CreateTransactionAdminPayload(request.GuildId, request.ToUserId, request.Amount)
        ]));

        return ApiResult.Ok();
    }

    private async Task<ValidationProblemDetails?> ValidateRequestAsync(TransferPointsRequest request)
    {
        var modelState = new ModelStateDictionary();

        await ValidateUserAsync(request.GuildId, request.FromUserId, modelState, nameof(request.FromUserId));
        await ValidateUserAsync(request.GuildId, request.ToUserId, modelState, nameof(request.ToUserId));

        var fromUserPoints = await FindUserPointsStatusAsync(request.GuildId, request.FromUserId);
        if (fromUserPoints < request.Amount)
            modelState.AddModelError(nameof(request.Amount), "NotEnoughPoints");

        return modelState.IsValid ? null : new ValidationProblemDetails(modelState);
    }

    private async Task<int> FindUserPointsStatusAsync(string guildId, string userId)
    {
        var query = DbContext.Leaderboard.AsNoTracking()
            .Where(o => o.GuildId == guildId && o.UserId == userId)
            .Select(o => o.YearBack);

        return await ContextHelper.ReadFirstOrDefaultEntityAsync(query);
    }

    private async Task ValidateUserAsync(string guildId, string userId, ModelStateDictionary modelState, string propertyName)
    {
        var user = await FindUserAsync(guildId, userId);
        if (user is null)
        {
            modelState.AddModelError(propertyName, "UnknownUser");
            return;
        }

        if (!user.IsUser)
            modelState.AddModelError(propertyName, "User is bot.");
        if (user.PointsDisabled)
            modelState.AddModelError(propertyName, "User have disabled points.");
    }
}
