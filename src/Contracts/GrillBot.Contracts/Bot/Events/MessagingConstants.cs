namespace GrillBot.Contracts.Bot.Events;

/// <summary>
/// Broker addresses for everything consumed by the Discord bot itself.
/// </summary>
public static class MessagingConstants
{
    public const string Exchange = "grillbot";

    public static class RoutingKeys
    {
        public const string CreatedMessage = "created-message";

        // Not "edit-message": the broker keeps binding that older key to the bot's main queue, so every message
        // would arrive twice.
        public const string EditMessage = "discord-edit";

        public const string ErrorNotification = "error-notification";

        // Not "send-message", for the same reason.
        public const string SendMessage = "discord-send";
    }
}
