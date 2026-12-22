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
/// application consumes only its own queue.
/// </summary>
public static class MessageTopology
{
    public static readonly IReadOnlyList<MessageRoute> Routes =
    [
        // Audit log
        new(typeof(AuditLogEvents.DeleteAuditLogRecordsCommand), AuditLogEvents.MessagingConstants.Exchange,
            AuditLogEvents.MessagingConstants.RoutingKeys.BulkDelete, Queues.AuditLogService),
        new(typeof(AuditLogEvents.StartAuditLogArchivationCommand), AuditLogEvents.MessagingConstants.Exchange,
            AuditLogEvents.MessagingConstants.RoutingKeys.StartArchivation, Queues.AuditLogService),
        // The bot enriches the archive with its own data and owns the blob storage it is stored to.
        new(typeof(AuditLogEvents.AuditLogArchiveDataPreparedEvent), AuditLogEvents.MessagingConstants.Exchange,
            AuditLogEvents.MessagingConstants.RoutingKeys.ArchiveDataPrepared, Queues.Bot),
        new(typeof(AuditLogCreate.CreateItemsMessage), AuditLogEvents.MessagingConstants.Exchange,
            AuditLogEvents.MessagingConstants.RoutingKeys.CreateItems, Queues.AuditLogService),
        new(typeof(AuditLogRecalculation.RecalculationPayload), AuditLogEvents.MessagingConstants.Exchange,
            AuditLogEvents.MessagingConstants.RoutingKeys.UserRecalculation, Queues.AuditLogService),
        // Owned by the audit log context, but the blob storage it deletes from lives in the bot.
        new(typeof(AuditLogEvents.FileDeletePayload), AuditLogEvents.MessagingConstants.Exchange,
            AuditLogEvents.MessagingConstants.RoutingKeys.FileDelete, Queues.Bot),

        // Bot
        new(typeof(BotErrors.ErrorNotificationPayload), BotMessaging.Exchange,
            BotMessaging.RoutingKeys.ErrorNotification, Queues.Bot),
        new(typeof(CreatedDiscordMessagePayload), BotMessaging.Exchange,
            BotMessaging.RoutingKeys.CreatedMessage, Queues.Bot),
        new(typeof(DiscordEditMessagePayload), BotMessaging.Exchange,
            BotMessaging.RoutingKeys.EditMessage, Queues.Bot),
        new(typeof(DiscordSendMessagePayload), BotMessaging.Exchange,
            BotMessaging.RoutingKeys.SendMessage, Queues.Bot),

        // Emote
        new(typeof(EmoteEvents.EmoteEventPayload), EmoteEvents.MessagingConstants.Exchange,
            EmoteEvents.MessagingConstants.RoutingKeys.EmoteEvent, Queues.EmoteService),
        new(typeof(EmoteEvents.SynchronizeEmotesPayload), EmoteEvents.MessagingConstants.Exchange,
            EmoteEvents.MessagingConstants.RoutingKeys.Synchronization, Queues.EmoteService),
        new(typeof(GuildChannelDeletedPayload), EmoteEvents.MessagingConstants.Exchange,
            EmoteEvents.MessagingConstants.RoutingKeys.GuildChannelDeleted, Queues.EmoteService),
        new(typeof(EmoteSuggestionApprovalChangePayload), EmoteEvents.MessagingConstants.Exchange,
            EmoteEvents.MessagingConstants.RoutingKeys.SuggestionApprovalChange, Queues.EmoteService),
        new(typeof(EmoteSuggestionCancelVotePayload), EmoteEvents.MessagingConstants.Exchange,
            EmoteEvents.MessagingConstants.RoutingKeys.SuggestionCancelVote, Queues.EmoteService),
        new(typeof(EmoteSuggestionMessageCreatedPayload), EmoteEvents.MessagingConstants.Exchange,
            EmoteEvents.MessagingConstants.RoutingKeys.SuggestionMessageCreated, Queues.EmoteService),
        new(typeof(EmoteSuggestionMessageDeletedPayload), EmoteEvents.MessagingConstants.Exchange,
            EmoteEvents.MessagingConstants.RoutingKeys.SuggestionMessageDeleted, Queues.EmoteService),
        new(typeof(EmoteSuggestionRequestPayload), EmoteEvents.MessagingConstants.Exchange,
            EmoteEvents.MessagingConstants.RoutingKeys.SuggestionRequest, Queues.EmoteService),
        new(typeof(EmoteSuggestionUserVotePayload), EmoteEvents.MessagingConstants.Exchange,
            EmoteEvents.MessagingConstants.RoutingKeys.SuggestionUserVote, Queues.EmoteService),
        new(typeof(EmoteSuggestionVoteMessageCreatedPayload), EmoteEvents.MessagingConstants.Exchange,
            EmoteEvents.MessagingConstants.RoutingKeys.SuggestionVoteMessageCreated, Queues.EmoteService),

        // Invite
        new(typeof(InviteEvents.InviteCreatedPayload), InviteEvents.MessagingConstants.Exchange,
            InviteEvents.MessagingConstants.RoutingKeys.InviteCreated, Queues.InviteService),
        new(typeof(InviteEvents.SynchronizeGuildInvitesPayload), InviteEvents.MessagingConstants.Exchange,
            InviteEvents.MessagingConstants.RoutingKeys.SynchronizeGuildInvites, Queues.InviteService),
        new(typeof(InviteEvents.UserJoinedPayload), InviteEvents.MessagingConstants.Exchange,
            InviteEvents.MessagingConstants.RoutingKeys.UserJoined, Queues.InviteService),

        // Message
        new(typeof(MessageEvents.MessageReceivedPayload), MessageEvents.MessagingConstants.Exchange,
            MessageEvents.MessagingConstants.RoutingKeys.MessageReceived, Queues.MessageService),
        new(typeof(MessageEvents.SynchronizationPayload), MessageEvents.MessagingConstants.Exchange,
            MessageEvents.MessagingConstants.RoutingKeys.Synchronization, Queues.MessageService),

        // Points
        new(typeof(PointsEvents.CreateTransactionPayload), PointsEvents.MessagingConstants.Exchange,
            PointsEvents.MessagingConstants.RoutingKeys.CreateTransaction, Queues.PointsService),
        new(typeof(PointsEvents.CreateTransactionAdminPayload), PointsEvents.MessagingConstants.Exchange,
            PointsEvents.MessagingConstants.RoutingKeys.CreateTransactionAdmin, Queues.PointsService),
        new(typeof(PointsEvents.DeleteTransactionsPayload), PointsEvents.MessagingConstants.Exchange,
            PointsEvents.MessagingConstants.RoutingKeys.DeleteTransactions, Queues.PointsService),
        new(typeof(PointsEvents.SynchronizationPayload), PointsEvents.MessagingConstants.Exchange,
            PointsEvents.MessagingConstants.RoutingKeys.Synchronization, Queues.PointsService),
        new(typeof(PointsEvents.UserRecalculationPayload), PointsEvents.MessagingConstants.Exchange,
            PointsEvents.MessagingConstants.RoutingKeys.UserRecalculation, Queues.PointsService),

        // Remind
        new(typeof(RemindEvents.RemindMessageNotifyPayload), RemindEvents.MessagingConstants.Exchange,
            RemindEvents.MessagingConstants.RoutingKeys.RemindMessageNotify, Queues.RemindService),
        new(typeof(RemindEvents.SendRemindNotificationPayload), RemindEvents.MessagingConstants.Exchange,
            RemindEvents.MessagingConstants.RoutingKeys.SendRemindNotification, Queues.RemindService),

        // Rubbergod
        new(typeof(KarmaEvents.KarmaBatchPayload), RubbergodMessaging.Exchange,
            RubbergodMessaging.RoutingKeys.KarmaBatch, Queues.RubbergodService),
        new(typeof(PinEvents.ClearPinCachePayload), RubbergodMessaging.Exchange,
            RubbergodMessaging.RoutingKeys.ClearPinCache, Queues.RubbergodService),

        // Searching
        new(typeof(SearchingEvents.SearchItemPayload), SearchingEvents.MessagingConstants.Exchange,
            SearchingEvents.MessagingConstants.RoutingKeys.CreateSearchItem, Queues.SearchingService),
        new(typeof(SearchingEvents.SynchronizationPayload), SearchingEvents.MessagingConstants.Exchange,
            SearchingEvents.MessagingConstants.RoutingKeys.Synchronization, Queues.SearchingService),

        // Unverify
        new(typeof(UnverifyEvents.GuildUserLeftMessage), UnverifyEvents.MessagingConstants.Exchange,
            UnverifyEvents.MessagingConstants.RoutingKeys.GuildUserLeft, Queues.UnverifyService),
        new(typeof(UnverifyEvents.DeleteUnverifyLogRecordsCommand), UnverifyEvents.MessagingConstants.Exchange,
            UnverifyEvents.MessagingConstants.RoutingKeys.LogBulkDelete, Queues.UnverifyService),
        new(typeof(UnverifyEvents.StartUnverifyLogArchivationCommand), UnverifyEvents.MessagingConstants.Exchange,
            UnverifyEvents.MessagingConstants.RoutingKeys.StartLogArchivation, Queues.UnverifyService),
        new(typeof(UnverifyEvents.UnverifyLogArchiveDataPreparedEvent), UnverifyEvents.MessagingConstants.Exchange,
            UnverifyEvents.MessagingConstants.RoutingKeys.LogArchiveDataPrepared, Queues.Bot),
        new(typeof(UnverifyEvents.RecalculateMetricsMessage), UnverifyEvents.MessagingConstants.Exchange,
            UnverifyEvents.MessagingConstants.RoutingKeys.RecalculateMetrics, Queues.UnverifyService),
        new(typeof(UnverifyEvents.RecoverAccessMessage), UnverifyEvents.MessagingConstants.Exchange,
            UnverifyEvents.MessagingConstants.RoutingKeys.RecoverAccess, Queues.UnverifyService),
        new(typeof(UnverifyEvents.SetUnverifyMessage), UnverifyEvents.MessagingConstants.Exchange,
            UnverifyEvents.MessagingConstants.RoutingKeys.SetUnverify, Queues.UnverifyService),
        new(typeof(UnverifyEvents.SynchronizationMessage), UnverifyEvents.MessagingConstants.Exchange,
            UnverifyEvents.MessagingConstants.RoutingKeys.Synchronization, Queues.UnverifyService),

        // User management
        new(typeof(UserManagementEvents.NicknameChangedMessage), UserManagementEvents.MessagingConstants.Exchange,
            UserManagementEvents.MessagingConstants.RoutingKeys.NicknameChanged, Queues.UserManagementService),

        // User management - birthdays
        new(typeof(UserManagementCommands.SetBirthdayCommand), UserManagementEvents.MessagingConstants.Exchange,
            UserManagementEvents.MessagingConstants.RoutingKeys.SetBirthday, Queues.UserManagementService),
        new(typeof(UserManagementCommands.RemoveBirthdayCommand), UserManagementEvents.MessagingConstants.Exchange,
            UserManagementEvents.MessagingConstants.RoutingKeys.RemoveBirthday, Queues.UserManagementService),
        new(typeof(UserManagementEvents.BirthdayChangedEvent), UserManagementEvents.MessagingConstants.Exchange,
            UserManagementEvents.MessagingConstants.RoutingKeys.BirthdayChanged, Queues.Bot),

        // User management - infractions
        new(typeof(UserManagementEvents.MemberWarningPayload), UserManagementEvents.MessagingConstants.Exchange,
            UserManagementEvents.MessagingConstants.RoutingKeys.MemberWarning, Queues.UserManagementService),
        new(typeof(UserManagementEvents.TimeoutPayload), UserManagementEvents.MessagingConstants.Exchange,
            UserManagementEvents.MessagingConstants.RoutingKeys.Timeout, Queues.UserManagementService),
        new(typeof(UserManagementEvents.UnverifyPayload), UserManagementEvents.MessagingConstants.Exchange,
            UserManagementEvents.MessagingConstants.RoutingKeys.Unverify, Queues.UserManagementService),
        new(typeof(UserManagementEvents.UnverifyModifyPayload), UserManagementEvents.MessagingConstants.Exchange,
            UserManagementEvents.MessagingConstants.RoutingKeys.UnverifyModify, Queues.UserManagementService)
    ];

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
    public static void ApplyBindings(WolverineOptions options)
    {
        foreach (var route in Routes)
        {
            options.UseRabbitMq()
                .BindExchange(route.Exchange, exchange => exchange.ExchangeType = ExchangeType.Direct)
                .ToQueue(route.Queue, route.RoutingKey);
        }
    }
}
