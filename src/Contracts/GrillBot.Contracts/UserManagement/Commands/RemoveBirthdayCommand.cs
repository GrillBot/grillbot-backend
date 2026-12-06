namespace GrillBot.Contracts.UserManagement.Commands;

/// <summary>
/// Removes the stored birth date of a user. Owned by UserManagementService.
/// </summary>
/// <param name="UserId">The user whose birth date is removed.</param>
public sealed record RemoveBirthdayCommand(ulong UserId);
