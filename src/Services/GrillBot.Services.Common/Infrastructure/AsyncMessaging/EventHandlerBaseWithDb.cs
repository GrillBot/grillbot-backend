using GrillBot.Services.Common.EntityFramework.Helpers;
using Microsoft.EntityFrameworkCore;

namespace GrillBot.Services.Common.Infrastructure.AsyncMessaging;

/// <summary>
/// <see cref="EventHandlerBase"/> plus the service's database, wrapped in the same
/// <see cref="ContextHelper{TDbContext}"/> the API actions use so query timings land on the
/// same counters.
/// <para>
/// With "AsyncMessaging:Durable" the whole handler runs in one database transaction, and the messages it
/// publishes are stored in it. Wolverine starts that transaction only for a handler that takes its context as
/// a constructor parameter, which is why it is one here and is not resolved from the service provider. Changes
/// still tracked when the handler returns are saved too, so a handler that gives up must clear them.
/// </para>
/// </summary>
public abstract class EventHandlerBaseWithDb<TDbContext> : EventHandlerBase where TDbContext : DbContext
{
    protected TDbContext DbContext => ContextHelper.DbContext;
    protected ContextHelper<TDbContext> ContextHelper { get; }

    protected EventHandlerBaseWithDb(TDbContext dbContext, IServiceProvider serviceProvider) : base(serviceProvider)
    {
        ContextHelper = new ContextHelper<TDbContext>(CounterManager, dbContext, CounterKey);
    }
}
