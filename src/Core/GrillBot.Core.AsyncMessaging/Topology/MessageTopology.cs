using GrillBot.Contracts.AuditLog.Enums;
using GrillBot.Contracts.Bot.Events.Messages;
using GrillBot.Contracts.Emote.Events.Guild;
using GrillBot.Contracts.Emote.Events.Suggestions;
using Wolverine;
using Wolverine.RabbitMQ;
using AuditLogEvents = GrillBot.Contracts.AuditLog.Events;
using AuditLogCreate = GrillBot.Contracts.AuditLog.Events.Create;
using AuditLogRecalculation = GrillBot.Contracts.AuditLog.Events.Recalculation;
using BotErrors = GrillBot.Contracts.Bot.Events.Errors;
using BotMessaging = GrillBot.Contracts.Bot.Events.MessagingConstants;
using EmoteEvents = GrillBot.Contracts.Emote.Events;
using InviteEvents = GrillBot.Contracts.Invite.Events;
using KarmaEvents = GrillBot.Contracts.Rubbergod.Events.Karma;
using MessageEvents = GrillBot.Contracts.Message.Events;
using PinEvents = GrillBot.Contracts.Rubbergod.Events.Pins;
using PointsEvents = GrillBot.Contracts.Points.Events;
using RemindEvents = GrillBot.Contracts.Remind.Events;
using RubbergodMessaging = GrillBot.Contracts.Rubbergod.Events.MessagingConstants;
using SearchingEvents = GrillBot.Contracts.Searching.Events;
using UnverifyEvents = GrillBot.Contracts.Unverify.Events;
using UserManagementCommands = GrillBot.Contracts.UserManagement.Commands;
using UserManagementEvents = GrillBot.Contracts.UserManagement.Events;

namespace GrillBot.Core.AsyncMessaging.Topology;

/// <summary>
/// The complete broker topology in one table: which exchange and routing key every
/// integration event is published with, and which service's queue consumes it.
///
/// Both publishing and bindings are applied everywhere: any application may send any
/// message, and applications start in no particular order. Listening is separate - an
/// application consumes only its own queues.
///
/// Every route also says which messages must not run at the same time (<see cref="MessageGroup"/>).
/// The group follows from the data the handler reads and writes, so check it again when a handler
/// starts to touch something else.
/// </summary>
public static class MessageTopology
{
    public static readonly IReadOnlyList<MessageRoute> Routes =
    [
        // Audit log
        new(
            MessageType: typeof(AuditLogEvents.DeleteAuditLogRecordsCommand),
            Exchange: AuditLogEvents.MessagingConstants.Exchange,
            RoutingKey: AuditLogEvents.MessagingConstants.RoutingKeys.BulkDelete,
            Queue: Queues.AuditLogService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(AuditLogEvents.StartAuditLogArchivationCommand),
            Exchange: AuditLogEvents.MessagingConstants.Exchange,
            RoutingKey: AuditLogEvents.MessagingConstants.RoutingKeys.StartArchivation,
            Queue: Queues.AuditLogService,
            Group: MessageGroup.Serial
        ),
        // The bot enriches the archive with its own data and owns the blob storage it is stored to.
        new(
            MessageType: typeof(AuditLogEvents.AuditLogArchiveDataPreparedEvent),
            Exchange: AuditLogEvents.MessagingConstants.Exchange,
            RoutingKey: AuditLogEvents.MessagingConstants.RoutingKeys.ArchiveDataPrepared,
            Queue: Queues.Bot,
            Group: MessageGroup.SerialAs("audit-log-archive")
        ),
        new(
            MessageType: typeof(AuditLogCreate.CreateItemsMessage),
            Exchange: AuditLogEvents.MessagingConstants.Exchange,
            RoutingKey: AuditLogEvents.MessagingConstants.RoutingKeys.CreateItems,
            Queue: Queues.AuditLogService,
            Group: MessageGroup.By<AuditLogCreate.CreateItemsMessage>(GetAuditLogItemsKey)
        ),
        new(
            MessageType: typeof(AuditLogRecalculation.RecalculationPayload),
            Exchange: AuditLogEvents.MessagingConstants.Exchange,
            RoutingKey: AuditLogEvents.MessagingConstants.RoutingKeys.UserRecalculation,
            Queue: Queues.AuditLogService,
            Group: MessageGroup.Serial
        ),
        // Owned by the audit log context, but the blob storage it deletes from lives in the bot.
        new(
            MessageType: typeof(AuditLogEvents.FileDeletePayload),
            Exchange: AuditLogEvents.MessagingConstants.Exchange,
            RoutingKey: AuditLogEvents.MessagingConstants.RoutingKeys.FileDelete,
            Queue: Queues.Bot,
            Group: MessageGroup.SerialAs("file-delete")
        ),

        // Bot
        new(
            MessageType: typeof(BotErrors.ErrorNotificationPayload),
            Exchange: BotMessaging.Exchange,
            RoutingKey: BotMessaging.RoutingKeys.ErrorNotification,
            Queue: Queues.Bot,
            Group: MessageGroup.SerialAs("error-notification")
        ),
        new(
            MessageType: typeof(CreatedDiscordMessagePayload),
            Exchange: BotMessaging.Exchange,
            RoutingKey: BotMessaging.RoutingKeys.CreatedMessage,
            Queue: Queues.Bot,
            Group: MessageGroup.SerialAs("created-message")
        ),
        new(
            MessageType: typeof(DiscordEditMessagePayload),
            Exchange: BotMessaging.Exchange,
            RoutingKey: BotMessaging.RoutingKeys.EditMessage,
            Queue: Queues.BotDiscord,
            Group: MessageGroup.By<DiscordEditMessagePayload>(o => $"channel/{o.ChannelId}")
        ),
        new(
            MessageType: typeof(DiscordSendMessagePayload),
            Exchange: BotMessaging.Exchange,
            RoutingKey: BotMessaging.RoutingKeys.SendMessage,
            Queue: Queues.BotDiscord,
            Group: MessageGroup.By<DiscordSendMessagePayload>(o => $"channel/{o.ChannelId}")
        ),

        // Emote
        new(
            MessageType: typeof(EmoteEvents.EmoteEventPayload),
            Exchange: EmoteEvents.MessagingConstants.Exchange,
            RoutingKey: EmoteEvents.MessagingConstants.RoutingKeys.EmoteEvent,
            Queue: Queues.EmoteService,
            Group: MessageGroup.By<EmoteEvents.EmoteEventPayload>(o => $"emote/{o.GuildId}/{o.UserId}/{o.EmoteId}")
        ),
        new(
            MessageType: typeof(EmoteEvents.SynchronizeEmotesPayload),
            Exchange: EmoteEvents.MessagingConstants.Exchange,
            RoutingKey: EmoteEvents.MessagingConstants.RoutingKeys.Synchronization,
            Queue: Queues.EmoteService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(GuildChannelDeletedPayload),
            Exchange: EmoteEvents.MessagingConstants.Exchange,
            RoutingKey: EmoteEvents.MessagingConstants.RoutingKeys.GuildChannelDeleted,
            Queue: Queues.EmoteService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(EmoteSuggestionApprovalChangePayload),
            Exchange: EmoteEvents.MessagingConstants.Exchange,
            RoutingKey: EmoteEvents.MessagingConstants.RoutingKeys.SuggestionApprovalChange,
            Queue: Queues.EmoteService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(EmoteSuggestionCancelVotePayload),
            Exchange: EmoteEvents.MessagingConstants.Exchange,
            RoutingKey: EmoteEvents.MessagingConstants.RoutingKeys.SuggestionCancelVote,
            Queue: Queues.EmoteService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(EmoteSuggestionMessageCreatedPayload),
            Exchange: EmoteEvents.MessagingConstants.Exchange,
            RoutingKey: EmoteEvents.MessagingConstants.RoutingKeys.SuggestionMessageCreated,
            Queue: Queues.EmoteService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(EmoteSuggestionMessageDeletedPayload),
            Exchange: EmoteEvents.MessagingConstants.Exchange,
            RoutingKey: EmoteEvents.MessagingConstants.RoutingKeys.SuggestionMessageDeleted,
            Queue: Queues.EmoteService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(EmoteSuggestionRequestPayload),
            Exchange: EmoteEvents.MessagingConstants.Exchange,
            RoutingKey: EmoteEvents.MessagingConstants.RoutingKeys.SuggestionRequest,
            Queue: Queues.EmoteService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(EmoteSuggestionUserVotePayload),
            Exchange: EmoteEvents.MessagingConstants.Exchange,
            RoutingKey: EmoteEvents.MessagingConstants.RoutingKeys.SuggestionUserVote,
            Queue: Queues.EmoteService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(EmoteSuggestionVoteMessageCreatedPayload),
            Exchange: EmoteEvents.MessagingConstants.Exchange,
            RoutingKey: EmoteEvents.MessagingConstants.RoutingKeys.SuggestionVoteMessageCreated,
            Queue: Queues.EmoteService,
            Group: MessageGroup.Serial
        ),

        // Invite
        new(
            MessageType: typeof(InviteEvents.InviteCreatedPayload),
            Exchange: InviteEvents.MessagingConstants.Exchange,
            RoutingKey: InviteEvents.MessagingConstants.RoutingKeys.InviteCreated,
            Queue: Queues.InviteService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(InviteEvents.SynchronizeGuildInvitesPayload),
            Exchange: InviteEvents.MessagingConstants.Exchange,
            RoutingKey: InviteEvents.MessagingConstants.RoutingKeys.SynchronizeGuildInvites,
            Queue: Queues.InviteService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(InviteEvents.UserJoinedPayload),
            Exchange: InviteEvents.MessagingConstants.Exchange,
            RoutingKey: InviteEvents.MessagingConstants.RoutingKeys.UserJoined,
            Queue: Queues.InviteService,
            Group: MessageGroup.Serial
        ),

        // Message
        new(
            MessageType: typeof(MessageEvents.MessageReceivedPayload),
            Exchange: MessageEvents.MessagingConstants.Exchange,
            RoutingKey: MessageEvents.MessagingConstants.RoutingKeys.MessageReceived,
            Queue: Queues.MessageService,
            Group: MessageGroup.By<MessageEvents.MessageReceivedPayload>(o => $"author/{o.Author.Id}")
        ),
        new(
            MessageType: typeof(MessageEvents.SynchronizationPayload),
            Exchange: MessageEvents.MessagingConstants.Exchange,
            RoutingKey: MessageEvents.MessagingConstants.RoutingKeys.Synchronization,
            Queue: Queues.MessageService,
            Group: MessageGroup.Serial
        ),

        // Points
        new(
            MessageType: typeof(PointsEvents.CreateTransactionPayload),
            Exchange: PointsEvents.MessagingConstants.Exchange,
            RoutingKey: PointsEvents.MessagingConstants.RoutingKeys.CreateTransaction,
            Queue: Queues.PointsService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(PointsEvents.CreateTransactionAdminPayload),
            Exchange: PointsEvents.MessagingConstants.Exchange,
            RoutingKey: PointsEvents.MessagingConstants.RoutingKeys.CreateTransactionAdmin,
            Queue: Queues.PointsService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(PointsEvents.DeleteTransactionsPayload),
            Exchange: PointsEvents.MessagingConstants.Exchange,
            RoutingKey: PointsEvents.MessagingConstants.RoutingKeys.DeleteTransactions,
            Queue: Queues.PointsService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(PointsEvents.SynchronizationPayload),
            Exchange: PointsEvents.MessagingConstants.Exchange,
            RoutingKey: PointsEvents.MessagingConstants.RoutingKeys.Synchronization,
            Queue: Queues.PointsService,
            Group: MessageGroup.Serial
        ),
        // Not per user: the ranking of one user is computed from the points of all others in the guild.
        new(
            MessageType: typeof(PointsEvents.UserRecalculationPayload),
            Exchange: PointsEvents.MessagingConstants.Exchange,
            RoutingKey: PointsEvents.MessagingConstants.RoutingKeys.UserRecalculation,
            Queue: Queues.PointsService,
            Group: MessageGroup.By<PointsEvents.UserRecalculationPayload>(o => $"guild/{o.GuildId}")
        ),

        // Remind
        new(
            MessageType: typeof(RemindEvents.RemindMessageNotifyPayload),
            Exchange: RemindEvents.MessagingConstants.Exchange,
            RoutingKey: RemindEvents.MessagingConstants.RoutingKeys.RemindMessageNotify,
            Queue: Queues.RemindService,
            Group: MessageGroup.By<RemindEvents.RemindMessageNotifyPayload>(o => $"remind/{o.RemindId}")
        ),
        new(
            MessageType: typeof(RemindEvents.SendRemindNotificationPayload),
            Exchange: RemindEvents.MessagingConstants.Exchange,
            RoutingKey: RemindEvents.MessagingConstants.RoutingKeys.SendRemindNotification,
            Queue: Queues.RemindService,
            Group: MessageGroup.By<RemindEvents.SendRemindNotificationPayload>(o => $"remind/{o.RemindId}")
        ),

        // Rubbergod
        new(
            MessageType: typeof(KarmaEvents.KarmaBatchPayload),
            Exchange: RubbergodMessaging.Exchange,
            RoutingKey: RubbergodMessaging.RoutingKeys.KarmaBatch,
            Queue: Queues.RubbergodService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(PinEvents.ClearPinCachePayload),
            Exchange: RubbergodMessaging.Exchange,
            RoutingKey: RubbergodMessaging.RoutingKeys.ClearPinCache,
            Queue: Queues.RubbergodService,
            Group: MessageGroup.Serial
        ),

        // Searching
        new(
            MessageType: typeof(SearchingEvents.SearchItemPayload),
            Exchange: SearchingEvents.MessagingConstants.Exchange,
            RoutingKey: SearchingEvents.MessagingConstants.RoutingKeys.CreateSearchItem,
            Queue: Queues.SearchingService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(SearchingEvents.SynchronizationPayload),
            Exchange: SearchingEvents.MessagingConstants.Exchange,
            RoutingKey: SearchingEvents.MessagingConstants.RoutingKeys.Synchronization,
            Queue: Queues.SearchingService,
            Group: MessageGroup.Serial
        ),

        // Unverify
        new(
            MessageType: typeof(UnverifyEvents.GuildUserLeftMessage),
            Exchange: UnverifyEvents.MessagingConstants.Exchange,
            RoutingKey: UnverifyEvents.MessagingConstants.RoutingKeys.GuildUserLeft,
            Queue: Queues.UnverifyService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(UnverifyEvents.DeleteUnverifyLogRecordsCommand),
            Exchange: UnverifyEvents.MessagingConstants.Exchange,
            RoutingKey: UnverifyEvents.MessagingConstants.RoutingKeys.LogBulkDelete,
            Queue: Queues.UnverifyService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(UnverifyEvents.StartUnverifyLogArchivationCommand),
            Exchange: UnverifyEvents.MessagingConstants.Exchange,
            RoutingKey: UnverifyEvents.MessagingConstants.RoutingKeys.StartLogArchivation,
            Queue: Queues.UnverifyService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(UnverifyEvents.UnverifyLogArchiveDataPreparedEvent),
            Exchange: UnverifyEvents.MessagingConstants.Exchange,
            RoutingKey: UnverifyEvents.MessagingConstants.RoutingKeys.LogArchiveDataPrepared,
            Queue: Queues.Bot,
            Group: MessageGroup.SerialAs("unverify-log-archive")
        ),
        new(
            MessageType: typeof(UnverifyEvents.RecalculateMetricsMessage),
            Exchange: UnverifyEvents.MessagingConstants.Exchange,
            RoutingKey: UnverifyEvents.MessagingConstants.RoutingKeys.RecalculateMetrics,
            Queue: Queues.UnverifyService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(UnverifyEvents.RecoverAccessMessage),
            Exchange: UnverifyEvents.MessagingConstants.Exchange,
            RoutingKey: UnverifyEvents.MessagingConstants.RoutingKeys.RecoverAccess,
            Queue: Queues.UnverifyService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(UnverifyEvents.SetUnverifyMessage),
            Exchange: UnverifyEvents.MessagingConstants.Exchange,
            RoutingKey: UnverifyEvents.MessagingConstants.RoutingKeys.SetUnverify,
            Queue: Queues.UnverifyService,
            Group: MessageGroup.Serial
        ),
        new(
            MessageType: typeof(UnverifyEvents.SynchronizationMessage),
            Exchange: UnverifyEvents.MessagingConstants.Exchange,
            RoutingKey: UnverifyEvents.MessagingConstants.RoutingKeys.Synchronization,
            Queue: Queues.UnverifyService,
            Group: MessageGroup.Serial
        ),

        // User management
        new(
            MessageType: typeof(UserManagementEvents.NicknameChangedMessage),
            Exchange: UserManagementEvents.MessagingConstants.Exchange,
            RoutingKey: UserManagementEvents.MessagingConstants.RoutingKeys.NicknameChanged,
            Queue: Queues.UserManagementService,
            Group: MessageGroup.By<UserManagementEvents.NicknameChangedMessage>(o => $"user/{o.UserId}")
        ),

        // User management - birthdays
        new(
            MessageType: typeof(UserManagementCommands.SetBirthdayCommand),
            Exchange: UserManagementEvents.MessagingConstants.Exchange,
            RoutingKey: UserManagementEvents.MessagingConstants.RoutingKeys.SetBirthday,
            Queue: Queues.UserManagementService,
            Group: MessageGroup.By<UserManagementCommands.SetBirthdayCommand>(o => $"user/{o.UserId}")
        ),
        new(
            MessageType: typeof(UserManagementCommands.RemoveBirthdayCommand),
            Exchange: UserManagementEvents.MessagingConstants.Exchange,
            RoutingKey: UserManagementEvents.MessagingConstants.RoutingKeys.RemoveBirthday,
            Queue: Queues.UserManagementService,
            Group: MessageGroup.By<UserManagementCommands.RemoveBirthdayCommand>(o => $"user/{o.UserId}")
        ),
        new(
            MessageType: typeof(UserManagementEvents.BirthdayChangedEvent),
            Exchange: UserManagementEvents.MessagingConstants.Exchange,
            RoutingKey: UserManagementEvents.MessagingConstants.RoutingKeys.BirthdayChanged,
            Queue: Queues.Bot,
            Group: MessageGroup.SerialAs("birthday-changed")
        ),

        // User management - infractions
        new(
            MessageType: typeof(UserManagementEvents.MemberWarningPayload),
            Exchange: UserManagementEvents.MessagingConstants.Exchange,
            RoutingKey: UserManagementEvents.MessagingConstants.RoutingKeys.MemberWarning,
            Queue: Queues.UserManagementService,
            Group: MessageGroup.By<UserManagementEvents.MemberWarningPayload>(o => $"user/{o.TargetUserId}")
        ),
        new(
            MessageType: typeof(UserManagementEvents.TimeoutPayload),
            Exchange: UserManagementEvents.MessagingConstants.Exchange,
            RoutingKey: UserManagementEvents.MessagingConstants.RoutingKeys.Timeout,
            Queue: Queues.UserManagementService,
            Group: MessageGroup.By<UserManagementEvents.TimeoutPayload>(o => $"user/{o.TargetUserId}")
        ),
        new(
            MessageType: typeof(UserManagementEvents.UnverifyPayload),
            Exchange: UserManagementEvents.MessagingConstants.Exchange,
            RoutingKey: UserManagementEvents.MessagingConstants.RoutingKeys.Unverify,
            Queue: Queues.UserManagementService,
            Group: MessageGroup.By<UserManagementEvents.UnverifyPayload>(o => $"unverify/{o.LogSetId}")
        ),
        new(
            MessageType: typeof(UserManagementEvents.UnverifyModifyPayload),
            Exchange: UserManagementEvents.MessagingConstants.Exchange,
            RoutingKey: UserManagementEvents.MessagingConstants.RoutingKeys.UnverifyModify,
            Queue: Queues.UserManagementService,
            Group: MessageGroup.By<UserManagementEvents.UnverifyModifyPayload>(o => $"unverify/{o.LogSetId}")
        )
    ];

    /// <summary>
    /// Tells Wolverine the group key of every message. Applied in every application: the publisher stamps the
    /// key on the message, and the consumer works it out itself when the message came without one.
    /// </summary>
    public static void ApplyGrouping(WolverineOptions options)
        => options.MessagePartitioning.ByRule(new MessageGroupingRule(Routes));

    /// <summary>
    /// Most audit log items are only inserted. Role and permission overwrite changes are different: the service
    /// looks up the first Discord audit log entry it has not stored yet, so two of them at once would claim the
    /// same one (BatchRequestProcessorBase in AuditLogService).
    /// </summary>
    private static string? GetAuditLogItemsKey(AuditLogCreate.CreateItemsMessage message)
    {
        var claimsDiscordEntry = message.Items.Exists(o => o.Type is
            LogType.MemberRoleUpdated or LogType.OverwriteCreated or LogType.OverwriteDeleted or LogType.OverwriteUpdated);

        return claimsDiscordEntry ? "discord-audit-log" : null;
    }

    /// <summary>
    /// Routes every known message type to its exchange and routing key. Applied in every
    /// application - publishing is not restricted to the owning service.
    /// </summary>
    public static void ApplyPublishing(WolverineOptions options)
    {
        foreach (var route in Routes)
        {
            options.Publish(rule => rule
                .Message(route.MessageType)
                .ToRabbitRoutingKey(route.Exchange, route.RoutingKey, exchange => exchange.ExchangeType = ExchangeType.Direct));
        }
    }

    /// <summary>
    /// Declares every queue and binds it to the exchanges and routing keys it consumes. Applied in
    /// every application, not only in the one that owns the queue: a direct exchange silently
    /// drops a message no queue is bound for, so a publisher that starts before the consumer has
    /// ever run would lose it - publisher confirms do not report that.
    /// </summary>
    /// <param name="useAdditionalQueues">
    /// False sends everything to the main queue of its owner. Development does that, because two queues would
    /// mean two messages handled at the same time.
    /// </param>
    public static void ApplyBindings(WolverineOptions options, bool useAdditionalQueues)
    {
        foreach (var route in Routes)
        {
            var queue = useAdditionalQueues ? route.Queue : Queues.Additional.GetValueOrDefault(route.Queue, route.Queue);

            options.UseRabbitMq()
                .BindExchange(route.Exchange, exchange => exchange.ExchangeType = ExchangeType.Direct)
                .ToQueue(queue, route.RoutingKey);
        }
    }
}
