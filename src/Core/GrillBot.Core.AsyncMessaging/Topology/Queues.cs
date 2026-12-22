namespace GrillBot.Core.AsyncMessaging.Topology;

/// <summary>
/// The queues of all deployables. Every name in <see cref="All"/> is a key in
/// docker/deployables.json, which is also the image tag, the Swarm service name
/// (grillbot_&lt;name&gt;) and the health-check path. Renaming one means renaming all four.
/// </summary>
public static class Queues
{
    public const string Bot = "bot";

    /// <summary>
    /// Sending and editing Discord messages. Discord's rate limits can slow these down for minutes, which must
    /// not hold up the bot's other work.
    /// </summary>
    public const string BotDiscord = "bot_discord";

    public const string AuditLogService = "audit_log_service";
    public const string EmoteService = "emote_service";
    public const string IdentityService = "identity_service";
    public const string ImageProcessingService = "image_processing_service";
    public const string InviteService = "invite_service";
    public const string MessageService = "message_service";
    public const string PointsService = "points_service";
    public const string RemindService = "remind_service";
    public const string RubbergodService = "rubbergod_service";
    public const string SearchingService = "searching_service";
    public const string UnverifyService = "unverify_service";
    public const string UserManagementService = "user_management_service";

    /// <summary>
    /// The main queue of each deployable.
    /// </summary>
    public static readonly IReadOnlySet<string> All = new HashSet<string>
    {
        Bot,
        AuditLogService,
        EmoteService,
        IdentityService,
        ImageProcessingService,
        InviteService,
        MessageService,
        PointsService,
        RemindService,
        RubbergodService,
        SearchingService,
        UnverifyService,
        UserManagementService
    };

    /// <summary>
    /// Queues a deployable listens to next to its main one, with the main queue of their owner. For work whose
    /// delays must not hold up the main queue.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Additional = new Dictionary<string, string>
    {
        [BotDiscord] = Bot
    };
}
