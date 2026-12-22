using GrillBot.Contracts.UserManagement.Commands;
using UserManagementService.Core.Entity;
using Wolverine;

namespace UserManagementService.Handlers.Birthday;

public class SetBirthdayCommandHandler(UserManagementContext dbContext, IServiceProvider serviceProvider) : BirthdayCommandHandlerBase(dbContext, serviceProvider)
{
    public async Task HandleAsync(SetBirthdayCommand command, Envelope envelope, CancellationToken cancellationToken)
    {
        if (!await IsAuthorizedAsync(envelope, command.UserId))
            return;

        var user = await FindUserAsync(command.UserId, cancellationToken);
        if (user is null)
        {
            user = new GlobalUser { UserId = command.UserId };
            await DbContext.AddAsync(user, cancellationToken);
        }

        var haveBirthdayBefore = user.HaveBirthday;
        user.SetBirthday(command.Birthday);

        await ContextHelper.SaveChangesAsync(cancellationToken);
        await NotifyChangeAsync(command.UserId, haveBirthdayBefore, user.HaveBirthday);
    }
}
