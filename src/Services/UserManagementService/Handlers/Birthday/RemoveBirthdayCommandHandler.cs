using GrillBot.Contracts.UserManagement.Commands;
using UserManagementService.Core.Entity;
using Wolverine;

namespace UserManagementService.Handlers.Birthday;

public class RemoveBirthdayCommandHandler(UserManagementContext dbContext, IServiceProvider serviceProvider) : BirthdayCommandHandlerBase(dbContext, serviceProvider)
{
    public async Task HandleAsync(RemoveBirthdayCommand command, Envelope envelope, CancellationToken cancellationToken)
    {
        if (!await IsAuthorizedAsync(envelope, command.UserId))
            return;

        // A user without a record has no birth date, so there is nothing to remove.
        var user = await FindUserAsync(command.UserId, cancellationToken);
        if (user is null)
            return;

        var haveBirthdayBefore = user.HaveBirthday;
        user.RemoveBirthday();

        await ContextHelper.SaveChangesAsync(cancellationToken);
        await NotifyChangeAsync(command.UserId, haveBirthdayBefore, user.HaveBirthday);
    }
}
