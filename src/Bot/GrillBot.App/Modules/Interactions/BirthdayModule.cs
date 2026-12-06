using Discord.Interactions;
using GrillBot.App.Actions.Api.V2;
using GrillBot.App.Actions.Commands.Birthday;
using GrillBot.App.Infrastructure;
using GrillBot.App.Infrastructure.Preconditions.Interactions;
using GrillBot.Contracts.UserManagement.Commands;
using GrillBot.Data.Models.API;

namespace GrillBot.App.Modules.Interactions;

[Group("birthdays", "Birthdays")]
[RequireUserPerms]
public class BirthdayModule(IServiceProvider serviceProvider) : InteractionsModuleBase(serviceProvider)
{
    [SlashCommand("today", "Finding out who's birthday is today.")]
    public async Task TodayBirthdayAsync()
    {
        using var command = await GetActionAsCommandAsync<GetTodayBirthdayInfo>();
        var result = await command.Command.ProcessAsync();
        var message = ((MessageResponse)result.Data!).Message;

        await SetResponseAsync(message, allowedMentions: AllowedMentions.None);
    }

    [SlashCommand("add", "Adding your date of birth.")]
    public async Task AddAsync(
        [Summary("when", "The date of your birthday. (Format: yyyy-mm-dd, if you don't want a year, enter 0001 as the year).")]
        [SensitiveParameter]
        DateTime when
    )
    {
        await SendViaRabbitAsync(new SetBirthdayCommand(User.Id, DateOnly.FromDateTime(when)));

        // Replace the command response with a plain message, so the entered date isn't left visible in the channel.
        if (Context.Guild.CurrentUser.GuildPermissions.ManageMessages)
        {
            await ReplyAsync(Context.User.Mention + " " + GetText(nameof(AddAsync), "Success"),
                allowedMentions: new AllowedMentions { AllowedTypes = AllowedMentionTypes.Users });
            await DeleteOriginalResponseAsync();
        }
        else
        {
            await SetResponseAsync(GetText(nameof(AddAsync), "Success"));
        }
    }

    [SlashCommand("remove", "Delete date of birth.")]
    public async Task RemoveAsync()
    {
        await SendViaRabbitAsync(new RemoveBirthdayCommand(User.Id));
        await SetResponseAsync(GetText(nameof(RemoveAsync), "Success"));
    }

    [SlashCommand("have", "Ask if I have my birthday saved?")]
    public async Task HaveAsync()
    {
        using var command = await GetCommandAsync<HaveBirthday>();

        var result = await command.Command.ProcessAsync();
        var localeKey = result ? "Yes" : "No";
        await SetResponseAsync(GetText(nameof(HaveAsync), localeKey));
    }
}
