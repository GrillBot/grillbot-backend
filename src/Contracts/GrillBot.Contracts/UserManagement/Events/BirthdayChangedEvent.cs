namespace GrillBot.Contracts.UserManagement.Events;

/// <summary>
/// UserManagementService stored or removed the birth date of a user. It never carries the date itself.
/// </summary>
/// <param name="UserId">The user whose birth date changed.</param>
/// <param name="HaveBirthday">Whether the user has a birth date stored now.</param>
public sealed record BirthdayChangedEvent(ulong UserId, bool HaveBirthday);
