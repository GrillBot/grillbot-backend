namespace GrillBot.Contracts.UserManagement.Commands;

/// <summary>
/// Stores the birth date of a user. Owned by UserManagementService.
/// </summary>
/// <param name="UserId">The user the birth date belongs to.</param>
/// <param name="Birthday">The birth date. Year 1 means the user doesn't want their age presented.</param>
public sealed record SetBirthdayCommand(ulong UserId, DateOnly Birthday);
