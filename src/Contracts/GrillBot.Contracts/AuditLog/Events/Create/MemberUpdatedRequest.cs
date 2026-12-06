namespace GrillBot.Contracts.AuditLog.Events.Create;

public class MemberUpdatedRequest
{
    public string UserId { get; set; } = null!;

    public DiffRequest<string?>? SelfUnverifyMinimalTime { get; set; }
    public DiffRequest<int?>? Flags { get; set; }
    public DiffRequest<bool?>? PointsDeactivated { get; set; }
    public DiffRequest<bool?>? HaveBirthday { get; set; }

    public MemberUpdatedRequest()
    {
    }

    public MemberUpdatedRequest(string userId, DiffRequest<string?>? selfUnverifyMinimalTime, DiffRequest<int?>? flags, DiffRequest<bool?>? pointsDeactivated,
        DiffRequest<bool?>? haveBirthday = null)
    {
        UserId = userId;
        SelfUnverifyMinimalTime = selfUnverifyMinimalTime;
        Flags = flags;
        PointsDeactivated = pointsDeactivated;
        HaveBirthday = haveBirthday;
    }

    public bool IsApiUpdate()
        => SelfUnverifyMinimalTime is not null || Flags is not null || PointsDeactivated is not null || HaveBirthday is not null;
}
