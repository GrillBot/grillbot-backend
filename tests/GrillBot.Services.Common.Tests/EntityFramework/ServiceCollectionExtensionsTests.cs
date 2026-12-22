using GrillBot.Services.Common.EntityFramework.Extensions;
using GrillBot.Services.Common.Infrastructure.AsyncMessaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GrillBot.Services.Common.Tests.EntityFramework;

[TestClass]
public class ServiceCollectionExtensionsTests
{
    [TestMethod]
    public void TheDatabaseDoesNotRetryOnItsOwn()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        var strategy = scope.ServiceProvider.GetRequiredService<TestContext>().Database.CreateExecutionStrategy();

        // A retrying strategy makes EF Core refuse the transactions that message handlers run in.
        Assert.IsFalse(strategy.RetriesOnFailure);
    }

    [TestMethod]
    public void TheDatabaseComesWithItsOutbox()
    {
        var services = new ServiceCollection();
        services.AddPostgresDatabaseContext<TestContext>("Host=localhost");

        Assert.Contains(o => o.ServiceType == typeof(MessageOutbox<TestContext>) && o.Lifetime == ServiceLifetime.Scoped, services);
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPostgresDatabaseContext<TestContext>("Host=localhost");

        return services.BuildServiceProvider();
    }

    private sealed class TestContext(DbContextOptions<TestContext> options) : DbContext(options);
}
