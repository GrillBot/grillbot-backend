using GrillBot.Contracts.UserManagement.Events;
using GrillBot.Database.Enums;
using Microsoft.Extensions.Logging;

namespace GrillBot.App.Handlers.AsyncMessaging.Users;

/// <summary>
/// Mirrors the "has a birthday stored" fact from UserManagementService into the user flags,
/// so the V1 user list can filter and show it without asking the service.
/// </summary>
public class BirthdayChangedEventHandler(
    GrillBotDatabaseBuilder _databaseBuilder,
    ILogger<BirthdayChangedEventHandler> _logger
)
{
    public async Task HandleAsync(BirthdayChangedEvent message, CancellationToken cancellationToken)
    {
        using var repository = _databaseBuilder.CreateRepository();

        var user = await repository.User.FindUserByIdAsync(message.UserId, cancellationToken: cancellationToken);
        if (user is null)
        {
            _logger.LogWarning("Unable to update the birthday flag. User {UserId} doesn't exist in the database.", message.UserId);
            return;
        }

        if (message.HaveBirthday)
            user.Flags |= (int)UserFlags.HaveBirthday;
        else
            user.Flags &= ~(int)UserFlags.HaveBirthday;

        await repository.CommitAsync();
    }
}
