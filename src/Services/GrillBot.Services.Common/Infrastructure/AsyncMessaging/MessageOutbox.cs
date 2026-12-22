using GrillBot.Core.AsyncMessaging.Extensions;
using GrillBot.Core.AsyncMessaging.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.Runtime;

namespace GrillBot.Services.Common.Infrastructure.AsyncMessaging;

/// <summary>
/// Saves data and publishes messages about it as one step, for code Wolverine does not wrap in a transaction
/// itself: API actions and <c>[NonTransactional]</c> handlers.
/// <para>
/// Messages leave only after the data is committed. With "AsyncMessaging:Durable" they are also stored in the
/// same transaction, so a crash right after the commit does not lose them.
/// </para>
/// </summary>
public class MessageOutbox<TDbContext>(
    TDbContext _dbContext,
    IMessageBus _messageBus,
    IServiceProvider _serviceProvider,
    IOptions<AsyncMessagingOptions> _options
) where TDbContext : DbContext
{
    /// <summary>
    /// Runs <paramref name="work"/> in a transaction and publishes the messages it returns. Changes it left
    /// unsaved are saved too. When anything fails, nothing is saved and nothing is published.
    /// </summary>
    public async Task SaveAndPublishAsync(Func<Task<IReadOnlyCollection<object>>> work, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        var messages = await work();

        if (!_options.Value.Durable)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            await _messageBus.PublishAllAsync(messages);
            return;
        }

        var outbox = _serviceProvider.GetRequiredService<IDbContextOutbox<TDbContext>>();
        await outbox.PublishAllAsync(messages);

        // Commits the transaction above. By default an outbox sends only once and silently drops the messages
        // of a second call in the same scope.
        await outbox.SaveChangesAndFlushMessagesAsync(MultiFlushMode.AllowMultiples, cancellationToken);
    }
}
