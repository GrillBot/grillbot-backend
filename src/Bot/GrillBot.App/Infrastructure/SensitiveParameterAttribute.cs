namespace GrillBot.App.Infrastructure;

/// <summary>
/// Marks an interaction command parameter whose value must never reach the audit log, e.g. a birth date.
/// The audit log keeps only the parameter name with a masked value.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class SensitiveParameterAttribute : Attribute
{
    public const string MaskedValue = "***";
}
