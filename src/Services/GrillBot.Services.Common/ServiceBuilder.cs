using GrillBot.Core;
using GrillBot.Core.AsyncMessaging;
using GrillBot.Core.AsyncMessaging.Options;
using GrillBot.Core.Configuration;

using GrillBot.Core.HealthCheck;
using GrillBot.Core.Metrics;
using GrillBot.Services.Common.Discord;
using GrillBot.Services.Common.Infrastructure.Api.Filters;
using GrillBot.Services.Common.Infrastructure.Api.OpenApi.Filters;
using GrillBot.Services.Common.Infrastructure.AsyncMessaging;
using GrillBot.Services.Common.Registrators;
using GrillBot.Services.Common.Telemetry;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Reflection;
using Wolverine;
using Wolverine.RabbitMQ;

namespace GrillBot.Services.Common;

public static class ServiceBuilder
{
    public static async Task<WebApplication> CreateWebAppAsync<TAppOptions>(
        Assembly runningAssembly,
        string[] args,
        Action<IServiceCollection, IConfiguration> configureServices,
        Action<KestrelServerOptions>? configureKestrel = null,
        Action<MvcOptions>? configureControllers = null,
        Action<IHealthChecksBuilder, IConfiguration>? configureHealthChecks = null,
        Func<IApplicationBuilder, IServiceProvider, Task>? preRunInitialization = null,
        Action<IApplicationBuilder>? configureMiddleware = null,
        Action<IApplicationBuilder>? configureDevOnlyMiddleware = null,
        Action<WolverineOptions>? configureWolverine = null,
        Action<IRabbitMqQueue>? configureWolverineQueue = null
    ) where TAppOptions : class
    {
        var builder = WebApplication.CreateBuilder(args);

        // Sensitive configuration: optionally load Docker/Swarm secrets from /run/secrets.
        builder.Configuration.AddDockerSecrets();

        // Kestrel
        builder.WebHost.ConfigureKestrel(opt =>
        {
            opt.AddServerHeader = false;

            if (configureKestrel is not null)
                configureKestrel(opt);
        });

        // Telemetry
        builder.AddTelemetryFeatures();

        // GrillBot.Core
        builder.Services.AddDiagnostic();
        builder.Services.AddCoreManagers();

        // MVC
        var mvcBuilder = builder.Services.AddControllers(opt =>
        {
            opt.RegisterCoreFilter();
            opt.Filters.Add<ModelValidationFilter>();
            opt.Filters.Add<ExceptionFilter>();

            if (configureControllers is not null)
                configureControllers(opt);
        });

        mvcBuilder.RegisterCommonControllers();

        // HealthChecks
        var healthChecks = Core.HealthCheck.HealthCheckExtensions.AddHealthChecks(builder.Services);
        if (configureHealthChecks is not null)
            configureHealthChecks(healthChecks, builder.Configuration);

        // OpenAPI
        builder.Services
            .AddEndpointsApiExplorer()
            .AddSwaggerGen(opt => opt.AddOperationFilterInstance(new RequireAuthorizationFilter()));

        // Static configuration
        builder.Services.Configure<RouteOptions>(opt => opt.LowercaseUrls = true);
        builder.Services.Configure<ForwardedHeadersOptions>(opt => opt.ForwardedHeaders = ForwardedHeaders.All);

        // AppSettings
        if (typeof(TAppOptions) != typeof(object))
            builder.Services.Configure<TAppOptions>(builder.Configuration);

        // Startup validation. The sensitive keys are empty placeholders in appsettings.json and
        // are expected to be overridden from /run/secrets or the environment; without this the
        // service would start on the placeholders and only fail on its first database call.
        // The "RabbitMQ" and "AsyncMessaging" sections are validated by UseAsyncMessaging below.
        builder.Services.AddValidatedOptionsWhenDeclared<ConnectionStringsOptions>(builder.Configuration, ConnectionStringsOptions.SectionName);

        // Registrators
        builder.Services.RegisterActionsFromAssembly(runningAssembly);
        builder.Services.RegisterValidatorsFromAssembly(runningAssembly);
        var isDurable = builder.Configuration.GetValue<bool>($"{AsyncMessagingOptions.SectionName}:{nameof(AsyncMessagingOptions.Durable)}");
        builder.UseAsyncMessaging(
            runningAssembly,
            opts =>
            {
                if (isDurable)
                    opts.UseDatabaseTransactions();
                configureWolverine?.Invoke(opts);
            },
            configureWolverineQueue
        );
        builder.Services.RegisterCacheFromAssembly(runningAssembly);

        // Other services and configurations.
        configureServices(builder.Services, builder.Configuration);

        builder.Services.AddDiscord(builder.Configuration);

        var app = builder.Build();

        app.Configuration.LogConfigurationSources(app.Logger);

        if (preRunInitialization is not null)
        {
            using var scope = app.Services.CreateScope();

            await app.InitDiscordAsync(scope.ServiceProvider);
            await preRunInitialization(app, scope.ServiceProvider);
        }

        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();

            if (configureDevOnlyMiddleware is not null)
                configureDevOnlyMiddleware(app);
        }

        if (configureMiddleware is not null)
            configureMiddleware(app);

        app.UseTelemetry();
        app.UseAuthorization();
        app.MapControllers();
        app.MapHealthChecks();

        return app;
    }

    public static Task<WebApplication> CreateWebAppAsync(
        Assembly runningAssembly,
        string[] args,
        Action<IServiceCollection, IConfiguration> configureServices,
        Action<KestrelServerOptions>? configureKestrel = null,
        Action<MvcOptions>? configureControllers = null,
        Action<IHealthChecksBuilder, IConfiguration>? configureHealthChecks = null,
        Func<IApplicationBuilder, IServiceProvider, Task>? preRunInitialization = null,
        Action<IApplicationBuilder>? configureMiddleware = null,
        Action<IApplicationBuilder>? configureDevOnlyMiddleware = null,
        Action<WolverineOptions>? configureWolverine = null,
        Action<IRabbitMqQueue>? configureWolverineQueue = null
    )
    {
        return CreateWebAppAsync<object>(
            runningAssembly,
            args,
            configureServices,
            configureKestrel,
            configureControllers,
            configureHealthChecks,
            preRunInitialization,
            configureMiddleware,
            configureDevOnlyMiddleware,
            configureWolverine,
            configureWolverineQueue
        );
    }
}
