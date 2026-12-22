# GrillBot Backend

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

Monorepo for the whole GrillBot backend: the Discord bot host, the shared core
libraries and all microservices. It replaces the former
[`grillbot`](https://github.com/grillbot/grillbot),
[`GrillBot.Core`](https://github.com/GrillBot/GrillBot.Core) and
[`GrillBot.Services`](https://github.com/GrillBot/GrillBot.Services) repositories,
which are archived.

GrillBot is a Discord bot for fun and management of the VUT FIT Discord server.

## Layout

| Path | Contents |
|---|---|
| `src/Core/` | Shared libraries (`GrillBot.Core`, `.AsyncMessaging`, `.HealthCheck`, `.Metrics`, `.Redis`, `.Services`) |
| `src/Contracts/` | `GrillBot.Contracts` — the integration commands, events, requests and responses exchanged between services, one folder per bounded context |
| `src/Bot/` | Discord bot host (`GrillBot.App` + `Cache`, `Common`, `Data`, `Database`) |
| `src/Services/` | `GrillBot.Services.Common`, 12 .NET microservices and the Node/TypeScript `Graphics` service |
| `tests/` | MSTest projects for the core libraries |
| `docker/` | Dockerfiles and `deployables.json`, the manifest driving CI image builds |
| `build/` | Build/CI helper scripts |

The libraries in `src/Core/` are consumed through **project references**. They are
no longer published as NuGet packages, so no private feed, personal access token
or `read:packages` scope is needed to build this repository.

Every contract has **exactly one** definition, in `src/Contracts/`. A service must
not keep a private copy of a type it exchanges with another service — that is what
the old per-repo split forced and what the `CS0436` suppressions used to hide.
`GrillBot.Core.Services` holds only the Refit client interfaces; the payloads they
carry come from `GrillBot.Contracts`. Contracts carry data, validation attributes
and self-contained invariants; anything that needs service state (options, the
database) belongs in a `ModelValidator<T>` in the owning service, which
`ModelValidationFilter` resolves and runs.

## Async messaging

Services talk to each other asynchronously through **WolverineFx over RabbitMQ**
(`src/Core/GrillBot.Core.AsyncMessaging`). The topology is:

- one **direct exchange per bounded context** — `points`, `audit-log`, `emote`,
  `unverify`, `grillbot`, …;
- one **queue per deployable**, named after its key in `docker/deployables.json`
  (`points_service`, `bot`, …). The bot has a second one, `bot_discord`, for sending and
  editing Discord messages, so that Discord's rate limits do not hold up its other work;
- a **routing key per message**, bound from the owning exchange to the queue of
  the service that handles it.

Every application declares the whole topology at startup, queues and bindings
included, although it listens only to its own queues. Applications start in no
particular order, and an exchange silently drops a message no queue is bound for.
Publisher confirms are on, so a publish completes only once the broker has the
message.

On shutdown Wolverine waits up to 30 s for running handlers, the host stops within
45 s, and the Swarm stack kills the container after 60 s (`stop_grace_period`).
Keep that order when changing any of them. An unfinished message is delivered again.
The bot logs out of Discord only after that (`DiscordService.StoppedAsync`), because
its handlers need the connection.

`Topology/MessageTopology.cs` is the single table mapping a message type to its
exchange and routing key, built from the `MessagingConstants` class of each
bounded context. Contracts themselves carry no transport: an integration event is
a plain `record` that knows nothing about queues, and a test asserts that every
event in `GrillBot.Contracts` has a route. Message records are named `*Payload`,
`*Message`, `*Command` (asks one service to do something) or `*Event` (reports
that something happened); the test recognizes all four suffixes.

Every route also names a **group** (`MessageGroup`): messages of one queue with the same
group key are never handled at the same time, and they keep their order (except that a
restart can return a few waiting messages in a different order). Different keys may run in
parallel once the application has more than one lane (`AsyncMessaging:Lanes`: 1, 3, 5,
7 or 9). The default is one lane, so one message at a time, and Development always uses one.
`audit_log_service`, `emote_service` and `message_service` have 3 lanes; `bot_discord` has 9, so a flood in one
channel delays few others. Choose the group by the data the handler reads and changes:

- `MessageGroup.Serial` — one by one with everything else marked like this in the queue. Use
  it when in doubt.
- `MessageGroup.SerialAs("name")` — a separate one-by-one line, for work that shares nothing
  with the rest of the queue.
- `MessageGroup.By<T>(o => $"user/{o.UserId}")` — one by one per user, channel or record. Two
  types that change the same data must produce the same key. A `null` key means no limit.

A group applies within one queue. Messages in `bot` and `bot_discord` run side by side, so
their handlers must not change the same data.

`Queues.Additional` lists such second queues and their owners. Each has its own lanes and
prefetch count in `AsyncMessaging:AdditionalQueues:<queue>`. Development does not use them:
everything goes to the main queue, so that only one message is handled at a time. When a
message moves to another queue, give it a **new routing key** as well. The broker keeps the
old binding, and with the old key every message would arrive in both queues.

New messages use the command/event pattern explicitly. A **command** is an
imperative request with exactly one owning consumer (`SetBirthdayCommand` → UserManagementService)
and lives in the bounded context's `Commands/` folder. An **event** is a past-tense fact
the owner publishes after its state changed, for any number of subscribers
(`BirthdayChangedEvent` → bot), and lives in `Events/`. Older command-shaped
messages (`*Payload`, `*Message`, `Start*Command`) stay in `Events/` until they are
touched.

Writing a handler needs no registration — Wolverine discovers any public class
whose name ends in `Handler` with a `Handle`/`HandleAsync` method whose first
argument is the message. Publishing is `IMessageBus.PublishAsync(payload)`, or
`PublishAsync(payload, currentUser)` to forward the caller's `Authorization`
header so the handler can act on their behalf.

A handler that throws gets the retry cooldowns from `AsyncMessaging:RetryCooldowns`,
then a Discord error notification and an audit log entry, then Wolverine's error
queue. Throw `TransientMessageException` when a retry is expected and the
notification should be skipped.

### Inbox and outbox

With `AsyncMessaging:Durable` an application keeps received and published messages in its own
database (schema `wolverine`, created and updated by Wolverine at startup, not by EF Core
migrations). The handler's data, the messages it publishes and the mark that the message
was handled are then committed in one transaction, so a crash loses nothing, a message
delivered twice is handled once (within an hour) and publishing survives a RabbitMQ outage.
The default is off; ImageProcessingService and IdentityService do not use it.

The bot uses it too, but its handlers mostly call Discord and create their database contexts
themselves, so nothing is committed together there. Its messages survive a crash, but a handler
caught in the middle runs again and may send a Discord message twice.

- **A handler takes its `DbContext` as a constructor parameter** and passes it to
  `EventHandlerBaseWithDb`. Wolverine opens the transaction only when it sees the context
  there; without it, data and messages are silently saved separately.
- **Do not open or commit a transaction in a handler.** Wolverine also calls
  `SaveChangesAsync` after the handler, so a handler that gives up must not leave changed
  entities behind. One that has to manage its own transaction is marked `[NonTransactional]`
  and uses `MessageOutbox` (`SetUnverifyHandler`).
- **API actions that save data and publish messages use `MessageOutbox<TContext>`.** It
  sends the messages only after the data is committed. A lone message without data can go
  through `IMessageBus`.
- Service databases have no `EnableRetryOnFailure`, which does not work with these
  transactions. Wolverine retries message handlers; API requests fail with a 500 while
  PostgreSQL restarts.
- The database account must be allowed to create the schema. Before turning the setting off
  again, `wolverine_incoming_envelopes` must have no unhandled rows and
  `wolverine_outgoing_envelopes` must be empty, because nothing reads them afterwards.

### Archivation

The audit log and the unverify log are archived by one bot job, `ArchivationJob`,
every day at 02:00. The job only publishes `StartAuditLogArchivationCommand` and
`StartUnverifyLogArchivationCommand`; everything else is asynchronous:

1. The service counts the expired records. Below its minimum it stops and
   publishes nothing.
2. Otherwise it selects the ids of the oldest expired records once (at most one
   capped batch per run), reads them by id page by page and streams them into a
   Brotli-compressed JSON file in the shared storage. The event
   (`AuditLogArchiveDataPreparedEvent` / `UnverifyLogArchiveDataPreparedEvent`)
   carries only the file name and the metadata, so it stays small whatever the
   archive size (RabbitMQ 4 rejects messages over 16 MiB).
3. The bot streams the file into the ZIP unparsed as `data.json`, writes the
   guilds, channels and users from its database into `lookups.json`, adds the
   audit log attachments one by one, uploads the ZIP to the
   `audit-log-archives-*` / `unverify-log-archives-*` blob container, publishes
   `DeleteAuditLogRecordsCommand` / `DeleteUnverifyLogRecordsCommand`, records
   the run as an audit log item of type `Archivation` and deletes the file.
   Archives made before this layout hold a single JSON with the lookups merged in.
4. After the delete the service starts the next run by itself while expired
   records remain (`ContinueArchivationSequence` on the delete command), so a
   backlog drains in one night. It is started from the delete handler, in the
   service's own queue, because only that guarantees it runs after the delete.
   The chain stops when nothing was deleted, below the minimum, or after
   `Archivation:MaxChainedRuns` runs.

**Shared storage.** `SharedStorage:Path` (default `/data/shared/archivation`) is
the `archivation` volume, mounted into `audit_log_service`, `unverify_service`
and `bot`. It works only because every container runs on one host - a multi-node
setup needs a different transport. Files are written as `*.partial` and renamed
when complete; a file name taken from a message must be a plain name inside the
directory (`SharedFileStorage` in `GrillBot.Core`). Each run deletes its own
leftovers older than `Archivation:SharedFileRetention` (crashed runs, events that
were never consumed). Locally the folder is `compose/.data/archivation`
(`SHARED_STORAGE_PATH`); a bot or service started from the IDE needs the same
folder as an absolute path in `SharedStorage:Path`. The folder is never created:
it must exist at startup, so a missing mount fails the start instead of giving
each container its own private folder.

Audit log retention is a list of rules in
`src/Services/AuditLogService/Core/Archivation/AuditLogRetention.cs` (conditions,
first match wins) with durations in `Archivation:RetentionMonths`; unmatched
records use `Archivation:DefaultRetentionMonths`. The generic policy that turns
the rules into one SQL predicate (a first-match `CASE WHEN rule1 THEN ... ELSE
default END`, so each rule appears once) is `RetentionPolicy<T>` in
`GrillBot.Services.Common`. Unverify keeps a single period,
`Archivation:ExpirationMilestone`, and never archives records of an active
unverify.

When adding an audit log rule:

- Test a child table with a correlated subquery over the context's set
  (`logMessages.Any(m => m.LogItemId == o.Id && ...)`), never through a
  navigation such as `o.LogMessage.Message` - a navigation becomes a `LEFT JOIN`
  of the whole child table into every query.
- Start the condition with the type test, so the subquery runs only for records
  of that type.
- Don't search whole log messages: they hold full stack traces stored in TOAST,
  and a `LIKE` over them decompresses all of it. The `GatewayReconnect` rule
  searches only the first 1000 characters.

The `items_to_archive` metric is not recalculated per created record - the
count also grows as records age, without any message. `ArchivationTelemetryWorker`
refreshes it every `Archivation:TelemetryRefreshInterval` (15 minutes), and the
archivation run and the bulk delete refresh it after they change it.

## Localization

The bot answers in Czech (`cs`), English (`en-US`, `en-GB`), Polish (`pl`),
Ukrainian (`uk`) and Russian (`ru`). The list lives in one place,
`Locales.Supported` in `src/Core/GrillBot.Core/Localization/Locales.cs`, together
with `Locales.Normalize`, which maps any Discord `UserLocale` or `Language` API
header onto a supported locale (`cs-CZ` → `cs`, `uk-UA` → `uk`, `en-AU` → `en-US`,
anything unknown → `en-US`).

Locale codes are ISO 639-1 language codes, as Discord, .NET and Humanizer use them:
`uk` is **Ukrainian** (Ukraine's country code `UA` is accepted as an alias, `ua` →
`uk`), and British English is `en-GB`. Keep `uk` in file names and stored values;
Discord rejects `ua` as a command localization locale.

- Texts are in `src/Bot/GrillBot.Data/Resources/Localization`: `messages.<locale>.json`
  for runtime texts (`TextsManager`) and `commands.<locale>.json` for slash-command
  metadata (Discord.Net `JsonLocalizationManager`). Every `*.json` there is copied to
  the output, so a new locale needs no `.csproj` edit.
- A text missing in a locale falls back to `en-US`. Only a key missing in `en-US`
  too throws.
- Counted texts have three plural forms, `One`, `Few` and `Many`;
  `Locales.GetPluralCategory` picks one using each language's CLDR rules. Languages
  with fewer forms repeat a text.
- For `pl`, `uk` and `ru`, command and option names stay English; only
  descriptions and choice labels are translated. Czech translates the names too.
- Services do not translate: they send localization keys and a locale, and the bot
  resolves them.
- CI runs `build/check-texts.py`, which requires every group to have all supported
  locales with the same keys and placeholders, and checks Discord's limits on
  command names and descriptions. Adding a locale means a new pair of files, a row
  in `Locales.Supported` (plus its plural rule) and the locale list in the script.

## Requirements

- [.NET SDK 10.0](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js 22+](https://nodejs.org) (only for `src/Services/Graphics`)
- [PostgreSQL](https://www.postgresql.org/) 13+ — one database per service
- [RabbitMQ](https://rabbitmq.com/) and [Redis](https://redis.io/)
- An Azure Storage account (or emulator) for the bot
- Docker, if you want to build images locally

On Debian-based Linux the runtime also needs `tzdata` and `libc6-dev`. Other
distributions are untested.

For development you will want Visual Studio 2022, JetBrains Rider or another
.NET-capable IDE, plus the [`dotnet-ef`](https://learn.microsoft.com/ef/core/cli/dotnet)
tool for code-first migrations.

## Building

```bash
dotnet restore GrillBot.Backend.slnx
dotnet build -c Release GrillBot.Backend.slnx
dotnet test --solution GrillBot.Backend.slnx
```

`nuget.config` clears any inherited package sources and maps every package to
nuget.org, so a user-level feed can't leak into restore.

Tests run on [Microsoft Testing Platform](https://learn.microsoft.com/dotnet/core/testing/microsoft-testing-platform-intro)
(`global.json` selects it for `dotnet test`): every `tests/*.Tests` project is an
MSTest executable, set up once in `tests/Directory.Build.props`. Run one project
with `dotnet test --project tests/GrillBot.Core.Tests`.

The `Graphics` service is built separately:

```bash
cd src/Services/Graphics && npm ci && npm run build
```

### Central configuration

- `Directory.Build.props` sets the target framework, language version, nullability
  and runtime identifier for every project. Do not repeat those in a `.csproj`.
- `Directory.Packages.props` pins every third-party NuGet version
  ([Central Package Management](https://learn.microsoft.com/nuget/consume-packages/central-package-management)).
  A `PackageReference` in a `.csproj` must **not** carry a `Version` attribute;
  add or bump the version in `Directory.Packages.props` instead.

## Configuration

Configuration is split by sensitivity:

- **Non-sensitive** settings (URLs, logging levels, feature toggles) live in the
  committed `appsettings.json` and/or environment variables.
- **Sensitive** settings (connection strings, API keys, Discord/RabbitMQ
  credentials, JWT signing material, …) are supplied out-of-band and never
  committed.

**Development** runs need `ASPNETCORE_ENVIRONMENT=Development` and a filled
`appsettings.Development.json` (git-ignored — `appsettings.*.json` is excluded).
Put local sensitive values there; it is loaded automatically after
`appsettings.json` and overrides it.

**Production** reads sensitive values from Docker (Swarm) **secrets** mounted at
`/run/secrets`. Every host (the bot and all services) loads them via the shared
`IConfigurationBuilder.AddDockerSecrets()` extension in `GrillBot.Core`. Loading
is optional — if `/run/secrets` is absent (e.g. local runs) it is a no-op. Two
secret file layouts are supported, and you may name the keys whatever you like:

- **Key-per-file** — the file name is the configuration key and the raw file
  content is its value (e.g. a secret named `ConnectionStrings__Default`).
- **JSON files** (`*.json`) — appsettings-shaped documents merged over the base
  configuration.

Precedence, lowest to highest:
`appsettings.json` < `appsettings.{Environment}.json` < `/run/secrets` <
environment variables < command-line arguments. `AddDockerSecrets()` inserts its
sources below the host's environment-variable provider rather than appending
them, so the rest of the ASP.NET Core defaults are left exactly as they are. A
startup log line lists the configuration sources that were actually loaded, so
you can confirm secrets were picked up.

> **Separate configuration keys with `__` in environment variables, never `:`.**
> The keys below are written in canonical `Section:Key` notation, but as an
> environment variable the separator must be a double underscore —
> `ConnectionStrings__Default`, `RabbitMQ__Hostname`, `Services__AuditLog__Api`.
> `Section:Key` happens to work on Windows and when a process is `exec`'d
> directly, but a name containing a colon is not a valid shell identifier, so any
> shell in between (`sh -c …`, an entrypoint wrapper, `su`, some CI runners)
> drops the variable outright and the setting silently reads as empty. Docker
> secret file names follow the same rule.

### Startup validation

Sensitive keys ship as **empty placeholders** in the committed `appsettings.json`,
so a missing override does not read as missing — it reads as an empty string. Left
unchecked, a host would start on those placeholders, report healthy and only fail
much later, on the first Discord login or database call.

Every host therefore validates the configuration it cannot run without **while it
starts**, using the standard options pipeline (`AddValidatedOptions(…)` in
`GrillBot.Core`, which binds the section, applies its `[Required]`/`IValidateOptions`
rules and calls `ValidateOnStart()`). A missing value stops the host with an
`OptionsValidationException` naming every key that was left empty, all at once.

What is checked is derived from what the application declares: a host that needs a
database or a Redis server ships the (empty) section, one that does not — for example
ImageProcessingService, which has neither — ships nothing and is left alone.

| Section | Validated | Where |
|---|---|---|
| `RabbitMQ` | `Hostname`, `Username`, `Password` | every host |
| `AsyncMessaging` | `QueueName` is present and is a key in `docker/deployables.json`; `RetryCooldowns` has at least one delay and none is negative; the number of lanes, prefetch count and timeouts are valid; `AdditionalQueues` names only queues the application owns | every host |
| `ConnectionStrings` | `Default` (`BotToken` stays optional — an empty one deliberately turns a service's Discord client off) | every host declaring the section |
| `Redis` | `Endpoint` (`Password` optional) | every host declaring the section |
| `Discord` | `Token` | the bot |
| `Auth:OAuth2` | `ClientId`, `ClientSecret` | the bot |
| `Services:IdentityService` | `Api`, `ClientId`, `ClientSecret` | the bot |
| `Identity` | `Issuer`, `SigningKeys`, `EncryptionKey` and every `Clients:<id>:Secret` (outside Development) | IdentityService |
| `Archivation` | every rule of `AuditLogRetention` has a positive `RetentionMonths` value; batch and page sizes, `TelemetryRefreshInterval`, `MaxChainedRuns` and `SharedFileRetention` are positive | AuditLogService |
| `Archivation` | `MaxItemsPerRun`, `ReadPageSize`, `MaxChainedRuns` and `SharedFileRetention` are positive | UnverifyService |
| `SharedStorage` | `Path` is absolute and writable (the `archivation` volume is mounted) | the bot, AuditLogService, UnverifyService |

Mandatory for the bot:

- `ConnectionStrings:Default` — main database
- `Discord:Token` — Discord authentication token
- `Auth:OAuth2:ClientId`, `Auth:OAuth2:ClientSecret` — Discord login for the admin sites
- `Services:IdentityService:ClientSecret` — the bot's client secret at IdentityService, which issues every token
- `RabbitMQ:Hostname`, `RabbitMQ:Username`, `RabbitMQ:Password`
- `Redis:Endpoint` — distributed cache

Recommended:

- `Discord:Logging:GuildId`, `Discord:Logging:ChannelId` — error notifications
- `Birthday:Notifications:GuildId`, `Birthday:Notifications:ChannelId`

Services take `ConnectionStrings:Default`, the `RabbitMQ:*` block and, where
applicable, `Redis:Endpoint`/`Redis:Password` and `Services:<Name>:Api`.

Broker credentials stay in `RabbitMQ:*`. The Wolverine tuning lives next to it in
the `AsyncMessaging` block of each `appsettings.json` — queue name, number of lanes,
inbox/outbox (`Durable`), additional queues, retry cooldowns, dead-letter expiration. `AsyncMessaging:QueueName` must equal the
application's key in `docker/deployables.json`; startup fails fast if it does not
(checked both while Wolverine is configured and by the startup validation above,
through the same validator).

When running the bot in Docker, bind `/GrillBotData` as a volume.

### Identity and tokens

`src/Services/IdentityService` issues every JWT in the system; the bot no longer
signs tokens itself. It is an OAuth 2.0 token server built on
[OpenIddict](https://documentation.openiddict.com/) (Apache-2.0), reachable only
on the LAN behind the bot, so it serves plain HTTP.

- **Endpoints:** `POST /connect/token`, the discovery document at
  `/.well-known/openid-configuration` and the public signing keys at
  `/.well-known/jwks`. The bot validates tokens against them
  (`JwtBearer` with `Authority = Services:IdentityService:Api`).
- **Grants:** `client_credentials` (service identity), `refresh_token`, and
  `urn:grillbot:grant-type:delegation` - the bot authenticates as client `bot`
  and asks for a token on behalf of a user or API client, supplying the role and
  permissions it computed. That grant is temporary, until IdentityService owns
  the permission model. Parameter and claim names are in
  `GrillBot.Contracts.Identity.IdentityProtocol`; callers use
  `IIdentityTokenClient` from `GrillBot.Core.Services`.
- **Claims** keep the names the bot used to write (`nameid`, `unique_name`,
  `role`, `GrillBot:Permissions`, ...), plus `sub`, `channel` and `aud=grillbot`,
  so AdminWeb, the legacy admins and `CurrentUserProvider` need no change.
- **Clients** are configured under `Identity:Clients:<id>` (secret + allowed grant
  types) and synchronized into the database on startup.
- **Token entries** are stored (that makes refresh tokens revocable) and pruned
  hourly; see `Identity:TokenPrune*`.
- **Refresh tokens rotate** on every use. Presenting a redeemed one again revokes
  every token of that sign-in, after a grace period for concurrent refreshes
  (`Identity:RefreshTokenReuseLeeway`, 30 s; `00:00:00` turns it off).

Keys, provided as secrets outside Development (Development falls back to
ephemeral keys, so tokens do not survive a restart):

```bash
# ES256 signing key -> Identity:SigningKeys:0:Pem (plus Identity:SigningKeys:0:KeyId)
openssl ecparam -name prime256v1 -genkey -noout | openssl pkcs8 -topk8 -nocrypt
# Refresh-token encryption key -> Identity:EncryptionKey
openssl rand -base64 32
```

**AdminWeb sessions.** AdminWeb never holds a token. `GET /api/session/login`
sends the browser to Discord and back, then the bot creates a server-side session
in Redis and sets an HttpOnly `__Host-grillbot.sid` cookie (`SameSite=Strict`).
`SessionTokenMiddleware` turns that cookie into the request's `Authorization`
header, renewing the 10-minute access token - and re-checking the user's role -
shortly before it expires. `GET /api/session/me` returns the signed-in user (204
when nobody is), `POST /api/session/logout` ends the session. Settings live in
`Auth:Session` (idle 7 days, absolute 30 days); in Development set
`Auth:Session:FrontendUrl` to `https://localhost:4200`, where AdminWeb runs.

The legacy admins keep `api/auth/token`, but the OAuth callback now hands them a
one-time code (valid one minute) instead of the user's Discord access token.

**Audit.** The bot writes every sign-in, refused sign-in (with the reason),
sign-out and session it ends itself (access revoked while renewing the token) to
AuditLogService as `LogType.Identity` (`IdentityAuditLog`), with the channel
(`web` / `legacy`) and the client IP. A token, cookie or session ID never goes into
the audit log or the logs: the API request log drops the `Authorization`,
`ApiKey` and `Cookie` headers, and IdentityService logs requests without their
bodies, which hold the tokens and client secrets.

To rotate the signing key, put the new key first and keep the old one listed
until the longest access token it signed has expired (one day at most); the first
key signs, all of them are published. `Identity:Issuer` must be the URL the other
hosts use to reach IdentityService, because the discovery document derives the
JWKS address from it.

## Local development with Docker Compose

`compose/` holds two standalone Docker Compose stacks (plain `docker compose`, not
Swarm) for running parts of the backend on your machine:

| File | Project | Contents |
|---|---|---|
| `compose/infrastructure.yml` | `grillbot-infra` | RabbitMQ (`5672`, UI `15672`), `redis-main` (`6379`), `redis-ephemeral` (`6380`) |
| `compose/database.yml` | `grillbot-db` | Optional PostgreSQL 18 (`5432`) with the `grillbot` role and all databases |
| `compose/grillbot.yml` | `grillbot` | The 13 microservices, on the development server's host ports `3005`–`3019` |

The infrastructure stack creates the `grillbot-dev` network, which the other two
stacks join, so start it first.

```bash
cp compose/.env.example compose/.env
docker compose -f compose/infrastructure.yml up -d
docker compose -f compose/database.yml up -d --wait
docker compose -f compose/grillbot.yml up -d
```

- **Database:** `compose/database.yml` is only for developers without a PostgreSQL
  server. On its first start (empty volume) `compose/database/init/` creates the
  `DB_USERNAME`/`DB_PASSWORD` role — not a superuser — and one database per service
  plus `GrillBotDev`, all owned by that role. The applications create their tables
  through EF Core migrations on startup. `.env.example` points `DB_HOST` at it
  (`postgres`); from the IDE use `localhost:5432`. With your own server, skip that
  stack and set `DB_HOST` to it instead. `down -v` wipes the data.

- **Run a subset** by naming services:
  `docker compose -f compose/grillbot.yml up -d points_service emote_service`.
- **Health:** every container is health-checked against its `/health` endpoint,
  so `docker compose ... ps` shows `healthy`/`unhealthy` and `up -d --wait` blocks
  until the started services are healthy. Services do not `depends_on` each other,
  so starting one never starts another.
- **Images** are pulled from GHCR when missing. `up -d --build <service>` builds
  from your working tree instead; `pull` returns to the published image.
- **Bot in the IDE, services in containers:** start both stacks. The bot's
  `appsettings.json` already points at `127.0.0.1:30xx`; in your
  `appsettings.Development.json` use `localhost` for `RabbitMQ:Hostname` and
  `localhost:6379` for `Redis:Endpoint`.
- **One service in the IDE:** `stop` its container, run it from the IDE against
  `localhost` for RabbitMQ and Redis. If a container calls it (`GRAPHICS_API`,
  `UNVERIFY_API`), point that variable at
  `http://host.docker.internal:<port>/` and re-run `up -d` for the caller.

## Deployment

`docker/deployables.json` lists every deployable unit. Its key is used as the
container image tag, the Docker Swarm service name and the health-check path, all
at once — for example `audit_log_service` becomes
`ghcr.io/grillbot/grillbot.services:audit_log_service`, Swarm service
`grillbot_audit_log_service`, health endpoint
`https://health.grillbot.eu/audit_log_service`. The bot is the exception and keeps
`ghcr.io/grillbot/grillbot:latest`.

`.github/workflows/ci.yml` derives both its change-detection filters and its
build matrix from that manifest. The `shares` field on each entry records the
dependency edges that project references create — a change under `src/Core/` or
`src/Contracts/` rebuilds every .NET image, a change in `GrillBot.Services.Common`
rebuilds every .NET service — so only the affected images are built, pushed, deployed via
`deploy-grillbot.sh <name>` over SSH, and health-checked.

> **Temporarily paused:** the `Deploy` and `Verify` jobs are disabled (`false &&`
> in their `if:`) while the deploy target is unavailable. CI still builds and
> pushes the images; deploy them by hand until the jobs are re-enabled.

To add a new service: create the project under `src/Services/`, add it to
`GrillBot.Backend.slnx`, and add an entry to `docker/deployables.json`. The
workflow needs no changes. On the server side, its Swarm service in
`production-server-configs` needs the Traefik labels and the `prometheus.scrape=true` /
`prometheus.port=<port>` labels. Grafana Alloy discovers it from those labels, so the
Alloy config needs no edit.

## Licence

GrillBot is released under the [MIT License](LICENSE). Contributions are accepted
under the same terms, see [CONTRIBUTING.md](CONTRIBUTING.md). Dependencies that need
attribution, or that are not plain MIT, are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). AutoMapper is pinned to its last
MIT release and is planned for removal.
