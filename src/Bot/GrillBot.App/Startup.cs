using System.Reflection;
using Discord.Interactions;
using GrillBot.App.Actions;
using GrillBot.App.Handlers;
using GrillBot.App.Services.Discord;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSwag;
using NSwag.Generation.Processors.Security;
using Quartz;
using GrillBot.App.Infrastructure.OpenApi;
using GrillBot.App.Infrastructure.Auth;
using GrillBot.App.Infrastructure.Options;
using GrillBot.App.Infrastructure.RequestProcessing;
using GrillBot.App.Jobs;
using GrillBot.App.Managers;
using GrillBot.Cache;
using Microsoft.AspNetCore.Mvc;
using GrillBot.Common;
using GrillBot.Common.FileStorage;
using GrillBot.Common.Services;
using GrillBot.Core;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authentication;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.OAuth;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using GrillBot.App.Infrastructure.JsonConverters;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.HttpLogging;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Resources;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using GrillBot.Core.Metrics;
using System.Diagnostics.Metrics;
using GrillBot.App.Telemetry;
using GrillBot.Core.Metrics.Services;
using GrillBot.Contracts.Identity;
using GrillBot.Core.Services.IdentityService;
using GrillBot.Core.AsyncMessaging;
using GrillBot.Core.Configuration;
using GrillBot.Core.IO.SharedStorage;

using GrillBot.Core.HealthCheck;

namespace GrillBot.App;

public class Startup
{
    public IConfiguration Configuration { get; }
    private IWebHostEnvironment HostEnvironment { get; }

    public Startup(IConfiguration configuration, IWebHostEnvironment environment)
    {
        Configuration = configuration;
        HostEnvironment = environment;
    }

    public void ConfigureServices(IServiceCollection services)
    {
        var connectionString = Configuration.GetConnectionString("Default");

        var discordConfig = new DiscordSocketConfig
        {
            GatewayIntents = GatewayIntents.All,
            LogLevel = LogSeverity.Verbose,
            MessageCacheSize = 5000,
            AlwaysDownloadDefaultStickers = false,
            AlwaysDownloadUsers = true,
            AlwaysResolveStickers = true,
            DefaultRetryMode = RetryMode.RetryRatelimit,
            SuppressUnknownDispatchWarnings = true,
            LogGatewayIntentWarnings = false,
            UseInteractionSnowflakeDate = false
        };

        var currentAssembly = Assembly.GetExecutingAssembly();
        var basePath = Path.GetDirectoryName(currentAssembly.Location)!;
        var localizationPath = Path.Combine(basePath, "Resources", "Localization");

        var interactionsConfig = new InteractionServiceConfig
        {
            DefaultRunMode = RunMode.Async,
            EnableAutocompleteHandlers = true,
            LogLevel = LogSeverity.Verbose,
            UseCompiledLambda = true,
            LocalizationManager = new JsonLocalizationManager(localizationPath, "commands"),
            AutoServiceScopes = true
        };

        var discordClient = new DiscordSocketClient(discordConfig);

        ManagersExtensions.AddLocalization(services, localizationPath, "messages");
        services.AddHelpers()
            .AddCommonManagers()
            .Configure<ApiBehaviorOptions>(opt => opt.SuppressModelStateInvalidFilter = true)
            .AddSingleton(discordClient)
            .AddSingleton<IDiscordClient>(discordClient)
            .AddSingleton(container => new InteractionService(container.GetRequiredService<DiscordSocketClient>(), interactionsConfig))
            .AddCaching(Configuration)
            .AddDatabase(connectionString!)
            .AddMemoryCache()
            .AddActions()
            .AddSingleton<BlobManagerFactory>()
            .AddSharedFileStorage(Configuration)
            .AddControllers(c =>
            {
                c.Filters.Add<ExceptionFilter>();
                c.Filters.Add<RequestFilter>();
                c.Filters.Add<ResultFilter>();
                c.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;

                c.CacheProfiles.Add("LookupListCache", new CacheProfile
                {
                    Duration = 5 * 60,
                    Location = ResponseCacheLocation.Client
                });
            })
            .AddNewtonsoftJson(setup => setup.SerializerSettings.Converters.Add(new SystemTextJsonToNewtonsoftConverter()));

        var referencedAssemblies = currentAssembly
            .GetReferencedAssemblies()
            .Where(o => o.Name!.StartsWith("GrillBot"))
            .Select(Assembly.Load)
            .ToArray();
        services.AddAutoMapper(_ => { }, new[] { new[] { currentAssembly }, referencedAssemblies }.SelectMany(o => o));

        services.AddAsyncMessaging(Configuration, HostEnvironment, currentAssembly);

        // Startup validation of the configuration the bot cannot run without. All of it is
        // declared as empty placeholders in appsettings.json and overridden from /run/secrets,
        // an appsettings.Development.json or the environment - so a missing override reads as an
        // empty string rather than as nothing, and without this the bot would come up, report
        // healthy and never connect. The "RabbitMQ", "AsyncMessaging" and "Redis" sections are
        // covered by AddAsyncMessaging and AddCaching above.
        services.AddValidatedOptions<ConnectionStringsOptions>(Configuration, ConnectionStringsOptions.SectionName);
        services.AddValidatedOptions<DiscordOptions>(Configuration, DiscordOptions.SectionName);
        services.AddValidatedOptions<OAuth2Options>(Configuration, OAuth2Options.SectionName);
        services.AddValidatedOptions<WebSessionOptions>(Configuration, WebSessionOptions.SectionName);

        services
            .AddHandlers()
            .AddManagers();
        Helpers.ServiceExtensions.AddHelpers(services);

        services.AddHostedService<DiscordService>();
        services.AddThirdPartyServices(Configuration);

        services
            .AddOpenApiDoc("v1", "WebAdmin API", "V1 API is only for web based administrations. If you're third party service, use API V2.", doc =>
            {
                doc.AddSecurity(JwtBearerDefaults.AuthenticationScheme, new OpenApiSecurityScheme
                {
                    BearerFormat = "JWT",
                    Description = "JWT Authentication token",
                    Name = "JWT",
                    Scheme = JwtBearerDefaults.AuthenticationScheme,
                    Type = OpenApiSecuritySchemeType.Http,
                    In = OpenApiSecurityApiKeyLocation.Header
                });

                doc.OperationProcessors.Add(new AspNetCoreOperationSecurityScopeProcessor(JwtBearerDefaults.AuthenticationScheme));
            })
            .AddOpenApiDoc("v2", "Third-party API",
                "API for third party application with ApiKey authentication. Any implementation of new endpoints is based on requirements. New requirement or access request (to obtain API key) you " +
                "can submit via issues on github or in #bot-development channel if you're in the VUT FIT discord guild.",
                doc =>
                {
                    doc.AddSecurity("ApiKey", new OpenApiSecurityScheme
                    {
                        Name = "ApiKey",
                        Scheme = "ApiKey",
                        Type = OpenApiSecuritySchemeType.ApiKey,
                        In = OpenApiSecurityApiKeyLocation.Header
                    });

                    doc.OperationProcessors.Add(new ApiKeyAuthProcessor());
                }
            )
            .AddOpenApiDoc("v3", "WebAdmin API", "Second generation of API for web based administrations. If you're third party service, use API V2.", doc =>
            {
                doc.AddSecurity(JwtBearerDefaults.AuthenticationScheme, new OpenApiSecurityScheme
                {
                    BearerFormat = "JWT",
                    Description = "JWT Authentication token",
                    Name = "JWT",
                    Scheme = JwtBearerDefaults.AuthenticationScheme,
                    Type = OpenApiSecuritySchemeType.Http,
                    In = OpenApiSecurityApiKeyLocation.Header
                });

                doc.OperationProcessors.Add(new AspNetCoreOperationSecurityScopeProcessor(JwtBearerDefaults.AuthenticationScheme));
            });

        services.AddQuartz(q =>
        {
            q.AddTriggeredJob<MessageCacheJob>(Configuration, "Discord:MessageCache:Period");
            q.AddTriggeredJob<RemindCronJob>(Configuration, "Reminder:CronJob");
            q.AddTriggeredJob<UnverifyCronJob>(Configuration, "Unverify:CheckPeriodTime");
            q.AddTriggeredJob<UserSynchronizationJob>(Configuration, "UserSyncPeriodTime");
            q.AddTriggeredJob<CacheCleanerJob>(Configuration, "CacheCleanerInterval");
            q.AddTriggeredJob<EmoteSuggestionsJob>(Configuration, "EmoteSuggestions:JobInterval");

            q.AddCronJob<BirthdayCronJob>("0 0 12 * * ?"); // Run every day at 12:00 PM
            q.AddCronJob<ArchivationJob>("0 0 2 ? * * *"); // Run every day at 2:00 AM (audit log + unverify log)
            q.AddCronJob<PointsJob>("0 0 3 ? * * *"); // Run every day at 3:00 AM
        });

        services.AddQuartzHostedService();

        services
            .AddAuthorization()
            .AddAuthentication(opt =>
            {
                opt.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                opt.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                opt.DefaultSignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            })
            .AddCookie()
            .AddJwtBearer(o =>
            {
                // Tokens are issued and signed (ES256) by IdentityService. The signing keys and the
                // issuer come from its discovery document, fetched over the LAN - hence plain HTTP.
                o.Authority = Configuration[$"{IdentityClientOptions.SectionName}:Api"];
                o.Audience = IdentityProtocol.DefaultAudience;
                o.RequireHttpsMetadata = false;
                o.SaveToken = true;
                o.IncludeErrorDetails = true;
            })
            .AddOAuth("Discord", opt =>
            {
                opt.AuthorizationEndpoint = "https://discord.com/oauth2/authorize";
                opt.TokenEndpoint = "https://discord.com/api/oauth2/token";
                opt.UserInformationEndpoint = "https://discord.com/api/users/@me";
                opt.AccessDeniedPath = "/AuthView/DiscordAuthFailed";
                opt.ClientId = Configuration["Auth:OAuth2:ClientId"]!;
                opt.ClientSecret = Configuration["Auth:OAuth2:ClientSecret"]!;
                opt.CallbackPath = new PathString("/api/auth/oauth2callback");

                opt.Scope.Add("identify");

                opt.ClaimActions.MapJsonKey(ClaimTypes.NameIdentifier, "id");
                opt.ClaimActions.MapJsonKey(ClaimTypes.Name, "username");
                opt.ClaimActions.MapJsonKey(ClaimTypes.GivenName, "global_name");

                opt.Events = new OAuthEvents
                {
                    OnCreatingTicket = async context =>
                    {
                        using var request = new HttpRequestMessage(HttpMethod.Get, context.Options.UserInformationEndpoint);
                        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.AccessToken);

                        using var response = await context.Backchannel.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, context.HttpContext.RequestAborted);
                        response.EnsureSuccessStatusCode();

                        var userJson = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
                        context.RunClaimActions(userJson);
                    }
                };
            });

        HealthCheckExtensions.AddHealthChecks(services)
            .AddCheck<DiscordHealthCheck>(nameof(DiscordHealthCheck))
            .AddNpgSql(connectionString!);

        services.Configure<ForwardedHeadersOptions>(opt => opt.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);

        services.AddHttpLogging(c => c.LoggingFields = HttpLoggingFields.All & ~HttpLoggingFields.ResponseBody);
        services.Configure<AspNetCoreTraceInstrumentationOptions>(opt => opt.Filter = ctx => ctx.Request.Path != "/metrics" && ctx.Request.Path != "/health");

        services.AddOpenTelemetry()
            .ConfigureResource(b => b.AddService("GrillBot"))
            .WithTracing(b => b
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddEntityFrameworkCoreInstrumentation()
                // Includes Quartz 4, which traces through its own "Quartz" ActivitySource.
                .AddSource("*")
                .AddOtlpExporter()
            )
            .WithMetrics(b => b
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddProcessInstrumentation()
                .AddPrometheusExporter()
                .AddMeter(TelemetryExtensions.METER_NAME)
                // Quartz 4 job metrics (OpenTelemetry.Instrumentation.Quartz only supports Quartz 3).
                .AddMeter("Quartz")
                // Wolverine's meter is named "Wolverine:<ServiceName>", so the wildcard is
                // required - a bare "Wolverine" matches nothing and the metrics never export.
                .AddMeter("Wolverine*")
            );

        services.AddSingleton(provider => provider.GetRequiredService<IMeterFactory>().Create(TelemetryExtensions.METER_NAME));
        services.AddHostedService<TelemetryService>();
        services.AddTelemetryCollector<GrillBotTelemetryCollector>();
    }

    public void Configure(IApplicationBuilder app, IWebHostEnvironment environment, ILoggerFactory loggerFactory)
    {
        Configuration.LogConfigurationSources(loggerFactory.CreateLogger("Configuration"));

        app.InitDatabase<GrillBotContext>();

        if (environment.IsProduction())
        {
            app.Use((ctx, next) =>
            {
                ctx.Request.Scheme = "https";
                return next();
            });
        }

        app.Use((context, next) =>
        {
            context.Response.Headers.Append("X-Frame-Options", "SAMEORIGIN");
            context.Response.Headers.Append("X-Xss-Protection", "1; mode=block");
            context.Response.Headers.Append("X-Content-Type-Options", "nosniff");

            return next();
        });

        app.UseTelemetry();
        app.UseForwardedHeaders();
        var corsOrigins = Configuration.GetSection("CORS:Origins").AsEnumerable()
            .Select(o => o.Value).Where(o => !string.IsNullOrEmpty(o)).ToArray();
        app.UseCors(policy => policy.WithMethods("GET", "POST", "PUT", "DELETE", "PATCH").AllowAnyHeader().WithOrigins(corsOrigins!).AllowCredentials());

        // AdminWeb session cookie -> bearer token, before anything authenticates the request.
        app.UseMiddleware<SessionTokenMiddleware>();

        app.UseResponseCaching();
        app.UseRouting();
        app.UseAuthorization();
        app.UseAuthentication();

        app.UseOpenApi();
        app.UseSwaggerUi(settings =>
        {
            settings.TransformToExternalPath = (route, request) =>
            {
                var pathBase = request.Headers["X-Forwarded-PathBase"].FirstOrDefault();
                return !string.IsNullOrEmpty(pathBase) ? pathBase + route : route;
            };
        });

        app.UseEndpoints(endpoints =>
        {
            endpoints.MapControllers();
            endpoints.MapHealthChecks();
        });
    }
}
