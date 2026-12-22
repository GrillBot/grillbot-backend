using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.Persistence;

namespace GrillBot.Services.Common.Infrastructure.AsyncMessaging;

public static class WolverineOptionsExtensions
{
    /// <summary>
    /// Runs every handler that takes a DbContext in one database transaction, together with the messages it
    /// publishes and the mark that its own message is handled. The lighter mode commits that mark separately,
    /// so a crash in between would run the handler again.
    /// </summary>
    public static void UseDatabaseTransactions(this WolverineOptions options)
    {
        options.UseEntityFrameworkCoreTransactions(TransactionMiddlewareMode.Eager);
        options.Policies.AutoApplyTransactions();
    }
}
