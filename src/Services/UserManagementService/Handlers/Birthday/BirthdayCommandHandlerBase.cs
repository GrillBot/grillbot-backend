using GrillBot.Contracts.AuditLog.Enums;
using GrillBot.Contracts.AuditLog.Events.Create;
using GrillBot.Contracts.UserManagement.Events;
using GrillBot.Core.AsyncMessaging.Extensions;
using GrillBot.Services.Common.Infrastructure.AsyncMessaging;
using UserManagementService.Core.Entity;
using Wolverine;

namespace UserManagementService.Handlers.Birthday;

/// <summary>
/// Shared rules of the birthday commands: only the user themself may change their birth date,
/// and every change is audited and announced only as a yes/no flag, never as the date.
/// </summary>
public abstract class BirthdayCommandHandlerBase(UserManagementContext dbContext, IServiceProvider serviceProvider) : EventHandlerBaseWithDb<UserManagementContext>(dbContext, serviceProvider)
{
    /// <summary>
    /// Checks that the command carried a token of the user it changes. Records the attempt otherwise.
    /// </summary>
    protected async Task<bool> IsAuthorizedAsync(Envelope envelope, ulong userId)
    {
        var currentUser = envelope.CurrentUser();
        if (currentUser.IsLogged && currentUser.Id == userId.ToString())
            return true;

        await NotifyUnauthorizedExecution(envelope.MessageType ?? GetType().Name);
        return false;
    }

    protected Task<GlobalUser?> FindUserAsync(ulong userId, CancellationToken cancellationToken)
        => ContextHelper.ReadFirstOrDefaultEntityAsync<GlobalUser>(o => o.UserId == userId, cancellationToken);

    protected async Task NotifyChangeAsync(ulong userId, bool haveBirthdayBefore, bool haveBirthdayAfter)
    {
        var logRequest = new LogRequest(LogType.MemberUpdated, DateTime.UtcNow, null, userId.ToString())
        {
            MemberUpdated = new MemberUpdatedRequest
            {
                UserId = userId.ToString(),
                HaveBirthday = new DiffRequest<bool?> { Before = haveBirthdayBefore, After = haveBirthdayAfter }
            }
        };

        await Publisher.PublishAsync(new CreateItemsMessage(logRequest));
        await Publisher.PublishAsync(new BirthdayChangedEvent(userId, haveBirthdayAfter));
    }
}
