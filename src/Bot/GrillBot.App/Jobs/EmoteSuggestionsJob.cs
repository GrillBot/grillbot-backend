using GrillBot.App.Infrastructure.Jobs;
using Emote;
using Quartz;

namespace GrillBot.App.Jobs;

[DisallowConcurrentExecution]
[DisallowUninitialized]
public class EmoteSuggestionsJob(
    IServiceProvider serviceProvider,
    IEmoteServiceClient _emoteService
) : Job(serviceProvider)
{
    protected override async Task RunAsync(IJobExecutionContext context, CancellationToken cancellationToken)
    {
        var result = await _emoteService.FinishSuggestionVotesAsync(cancellationToken);

        if (result > 0)
            context.Result = $"Finished votes: {result}";
    }
}
