using GrillBot.Core.Database.ValueObjects;
using System.ComponentModel.DataAnnotations;

namespace UserManagementService.Core.Entity;

/// <summary>
/// User data that doesn't depend on a guild.
/// </summary>
public class GlobalUser
{
    /// <summary>
    /// Year of a birth date the user stored without wanting their age presented.
    /// </summary>
    public const int BirthdayWithoutYear = 1;

    [Key]
    public DiscordIdValueObject UserId { get; set; }

    /// <summary>
    /// Birth date. Sensitive: it never leaves the service as a raw value.
    /// </summary>
    public DateOnly? Birthday { get; private set; }

    public bool HaveBirthday => Birthday is not null;

    public void SetBirthday(DateOnly birthday)
        => Birthday = birthday;

    public void RemoveBirthday()
        => Birthday = null;

    /// <summary>
    /// The age the user reaches on <paramref name="today"/>. Null when there is no birth date or the user doesn't want their age presented.
    /// </summary>
    public int? ComputeAge(DateOnly today)
    {
        if (Birthday is null || Birthday.Value.Year == BirthdayWithoutYear)
            return null;

        var birthday = Birthday.Value;
        var age = today.Year - birthday.Year;
        if (birthday.AddYears(age) > today)
            age--;

        return age;
    }
}
