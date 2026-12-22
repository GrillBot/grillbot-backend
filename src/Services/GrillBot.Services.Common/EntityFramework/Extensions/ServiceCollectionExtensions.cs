using GrillBot.Core;
using GrillBot.Services.Common.EntityFramework.Helpers.Factory;
using GrillBot.Services.Common.Infrastructure.AsyncMessaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace GrillBot.Services.Common.EntityFramework.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the database of a service. It deliberately has no EnableRetryOnFailure: EF Core then refuses
    /// the transactions that message handlers and <see cref="MessageOutbox{TDbContext}"/> run in. Message
    /// handlers are retried by Wolverine instead.
    /// </summary>
    public static IServiceCollection AddPostgresDatabaseContext<TContext>(
        this IServiceCollection services,
        string connectionString,
        Func<DbContextOptionsBuilder, DbContextOptionsBuilder>? efBuilder = null,
        Action<NpgsqlDbContextOptionsBuilder>? pgBuilder = null
    ) where TContext : DbContext
    {
        services.AddDatabaseContext<TContext>(b =>
        {
            b = b.UseNpgsql(
                connectionString,
                opt => pgBuilder?.Invoke(opt)
            );

            if (efBuilder is not null)
                b = efBuilder(b);

            return b;
        });

        services.AddScoped<IContextHelperFactory<TContext>, ContextHelperFactory<TContext>>();
        services.AddScoped<MessageOutbox<TContext>>();
        return services;
    }
}
