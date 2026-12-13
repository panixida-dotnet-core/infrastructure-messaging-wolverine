# PANiXiDA.Core.Infrastructure.Messaging.Wolverine

`PANiXiDA.Core.Infrastructure.Messaging.Wolverine` is a .NET library that connects PANiXiDA.Core application messaging abstractions to WolverineFx.

It provides an in-process mediator, in-process domain event publishing by default, optional Kafka topic routing for selected event types, and durable inbox/outbox support backed by PostgreSQL.

## Status

[![CI](https://github.com/panixida-dotnet-core/infrastructure-messaging-wolverine/actions/workflows/ci.yml/badge.svg)](https://github.com/panixida-dotnet-core/infrastructure-messaging-wolverine/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/PANiXiDA.Core.Infrastructure.Messaging.Wolverine.svg)](https://www.nuget.org/packages/PANiXiDA.Core.Infrastructure.Messaging.Wolverine)
[![NuGet downloads](https://img.shields.io/nuget/dt/PANiXiDA.Core.Infrastructure.Messaging.Wolverine.svg)](https://www.nuget.org/packages/PANiXiDA.Core.Infrastructure.Messaging.Wolverine)
[![Target Framework](https://img.shields.io/badge/target-net10.0-512BD4)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/github/license/panixida-dotnet-core/infrastructure-messaging-wolverine.svg)](LICENSE)

## Features

- `IMediator` implementation based on Wolverine in-process invocation.
- `IEventBus` implementation based on Wolverine EF Core outbox.
- `IScheduler` implementation for durable command and event scheduling through the same outbox.
- Typed recurring command registration from cron configuration sections.
- Default in-process event handling for domain events.
- Explicit Kafka producer and consumer registration per event type.
- Durable inbox and outbox policies for listeners, local queues, and external senders.
- PostgreSQL message storage with EF Core transaction integration.
- One shared Wolverine runtime and message-store schema across multiple module DbContexts.
- Request-scoped routing to keyed module `IUnitOfWork` and EF Core outbox services.
- FluentValidation validator registration from Wolverine discovery assemblies.
- Wolverine application assembly resolution from the entry assembly for pre-generated handler code.
- Runtime compilation support for Wolverine `TypeLoadMode.Auto`.

## Quick Start

### Requirements

- .NET 10 SDK
- PostgreSQL for Wolverine message storage
- Kafka 4.0 or later for consumers of external Kafka topics

Kafka and recurring-command option binding is generated at compile time, including derived `TOption` models; existing registration calls are unchanged.
Closed generic options are discovered through helpers in the current compilation and in referenced projects built with the Wolverine generator.
Full Native AOT support is not currently provided: the mediator still uses Wolverine runtime compilation and EF Core.

### Installation

Reference the package with its analyzer assets enabled:

```xml
<ItemGroup>
  <PackageReference Include="PANiXiDA.Core.Infrastructure.Messaging.Wolverine" Version="7.0.*" />
</ItemGroup>
```

### Upgrading from 6.x

Version 7 uses WolverineFx 7 and still targets .NET 10. Review the [Wolverine migration guide](https://wolverinefx.net/guide/migration) before deploying.

- Before starting the first 7.x node, upgrade **every 6.x node sharing the message store** to WolverineFx 6.67.1 or later, or disable schema changes on those older nodes with `AutoCreate.None`. Earlier 6.x migrations can drop schema objects added by 7.x. Include rollback instances in this plan.
- Plan a maintenance window for the PostgreSQL message store. Adding the outbox `timestamp` column can rewrite the table under an exclusive lock. Drain a large outbox first. If automatic migrations are disabled, apply the schema changes before starting 7.x.
- Provision the database before running EF Core migrations. The EF Core 10 PostgreSQL provider can call a removed Npgsql API when creating or deleting a database. For isolated tests, create the database through Npgsql and use EF Core to create the tables.
- Each handler class for the same message now has its own chain in both host setups. Transactional handlers commit independently. The modular setup already used this behavior. Review any single-DbContext handlers that relied on a shared transaction.
- Rebuild assemblies declaring or registering Kafka consumers. `KafkaConsumerOption.AutoOffsetReset` now uses `Dekaf.Consumer.AutoOffsetReset`. Remove `GroupProtocol` and replace `Error` with `None`. Use policy names in configuration because the numeric values of `Earliest` and `Latest` have switched places.
- Rebuild the host and regenerate pre-generated handlers with `dotnet run -- codegen write` if you ship them. The adapter keeps `TypeLoadMode.Auto`.
- Check central package pins against the new dependency graph, especially Npgsql 11 and Roslyn 5.9. Update Wolverine metric filters to use the `Wolverine` meter and dotted instrument names. The adapter's `Wolverine:Persistence` meter is unchanged.

### Minimal Setup

```csharp
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.DependencyInjection;

builder.Services.AddWolverineMediator<AppDbContext>();

builder.Host.UseWolverineMediator<AppDbContext>(
    builder.Configuration.GetConnectionString("PostgreSqlConnectionString")!,
    typeof(CreateUserHandler).Assembly);
```

`AddWolverineMediator<TDbContext>()` registers PANiXiDA `IMediator`, `IEventBus`, `IScheduler`, and the EF Core outbox dispatcher. It also enables outbox batching for the registered DbContext.

`UseWolverineMediator<TDbContext>()` configures Wolverine, PostgreSQL message storage, EF Core transactions, request middleware, FluentValidation validators from discovery assemblies, durable local queues, durable inbox, and durable outbox.

The package sets Wolverine's application assembly to the process entry assembly. This keeps generated handler code in the publishable application assembly when using Wolverine code generation commands such as `dotnet run -- codegen write`.

The package uses Wolverine `TypeLoadMode.Auto` and includes Wolverine runtime compilation support for handler code that has not been pre-generated.

### Modular Setup

Use the non-generic overload when a host contains multiple modules with independent write DbContexts:

```csharp
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.DependencyInjection;

builder.Host.UseWolverineMediator(
    builder.Configuration.GetConnectionString("PostgreSqlConnectionString")!,
    modules =>
    {
        modules.AddModule<IdentityWriteDbContext>(
            typeof(CreateUserCommand).Assembly,
            typeof(IdentityIntegrationEventHandler).Assembly);
        modules.AddModule<OrdersWriteDbContext>(
            typeof(CreateOrderCommand).Assembly,
            typeof(OrdersIntegrationEventHandler).Assembly);
    });
```

This overload registers one `IMediator`, one `IEventBus`, one `IScheduler`, and one Wolverine runtime. Both DbContexts are enrolled in the same PostgreSQL message store and therefore use the same durable inbox/outbox tables in the `wolverine` schema.

Each `AddModule<TDbContext>()` also creates a scoped `IOutboxDispatcher` registration keyed by `typeof(TDbContext)`. Outside the mediator pipeline, resolve it from the same DI scope as the module's DbContext:

```csharp
using Microsoft.Extensions.DependencyInjection;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.OutboxDispatcher;

var outbox = scope.ServiceProvider.GetRequiredKeyedService<IOutboxDispatcher>(
    typeof(OrdersWriteDbContext));
```

This selects the module's EF Core outbox directly. Resolve the module's keyed `IUnitOfWork` from the same scope to save changes. Within an explicit transaction, call `unitOfWork.SaveChangesAsync(cancellationToken)` before commit and `outbox.FlushAsync(cancellationToken)` after commit.

Handlers for the same event type are separated into independent local queues and transactions. Durable message identity includes the destination so fan-out handlers have independent inbox records, retries, and failure handling.

The first assembly passed to `AddModule<TDbContext>()` contains the module's requests and is owned by exactly one DbContext. Additional assemblies are used only for handler and validator discovery. Assigning one request assembly to different DbContexts is rejected during configuration.

The module persistence registration must expose keyed `IUnitOfWork` services under the corresponding DbContext types. `PANiXiDA.Core.Infrastructure.Persistence.Ef` does this automatically for write DbContexts. During a mediator request, the package activates the owning module and routes the existing non-generic `IUnitOfWork` and `IEventBus` abstractions to that module's transaction and EF Core outbox.

After a successful command, `SaveChangesBehavior` saves business changes and outbox messages through `IUnitOfWork.SaveChangesAsync`, with or without an explicit transaction. It runs after domain event collection and before `CommitTransactionBehavior`; `FlushOutgoingMessagesBehavior` releases messages after saving and transaction commit. Custom request pipelines must preserve this order. `IUnitOfWork.CommitTransactionAsync()` itself only completes the transaction.

`SaveChangesBehavior` is registered in both default and modular pipelines. The unit of work and outbox must use the same scoped DbContext.

Custom `IOutboxDispatcher` implementations must implement `SendAsync` and the `PublishAsync` overload accepting Wolverine `DeliveryOptions`. Preserve those options and add messages to the same transactional outbox without committing or flushing it.

Calls to `IUnitOfWork.SaveChangesAsync` and `IOutboxDispatcher.FlushAsync` require an explicit cancellation token. Pass `CancellationToken.None` when cancellation is not needed.

For ordinary Wolverine messages, including events, module selection is not based on the message assembly. Wolverine detects the transaction from the concrete handler's DbContext dependency. This allows handlers for one shared event contract to commit or roll back independently in different module schemas. A transactional handler must depend on exactly one write DbContext.

`IEventBus` and `IScheduler` share `IOutboxDispatcher`, which uses the keyed module outbox inside the mediator request pipeline and the current Wolverine message context inside native handlers. The inbox record, handler changes, and messages published or scheduled by a native handler therefore share its selected DbContext transaction.

Native handlers rely on Wolverine's transaction middleware to save changes and flush messages, so the modular dispatcher's `FlushAsync` is a no-op without an active mediator module.

Do not synchronously invoke a command from another module while the first module transaction is active. Separate DbContexts use separate local database transactions, so such a call cannot be atomic. Publish an event through the outbox and let the receiving module handle it independently.

### Scheduling

Inject `IScheduler` from `PANiXiDA.Core.Application.Messaging.Scheduling` into handlers:

```csharp
await scheduler.ScheduleAsync(command, TimeSpan.FromMinutes(15), cancellationToken);
await scheduler.ScheduleAtAsync(occurredEvent, publishAt, cancellationToken);
```

Commands use `SendAsync`; events use `PublishAsync`. Scheduling delays delivery and does not return handler results.
The adapters do not check messages or delivery options for null, reject negative delays, or check cancellation before dispatch. Delay values are passed unchanged to Wolverine. Persistence still passes the cancellation token to EF Core.
Inside mediator requests, scheduled messages use the active module's EF Core outbox and commit or roll back with its business changes.
Native Wolverine handlers use their enlisted message context. The configured PostgreSQL storage and durable queues preserve scheduled messages across restarts.

Outside handlers in modular setups, construct `WolverineScheduler` with the module's keyed `IOutboxDispatcher` resolved using `typeof(AppDbContext)`. Single-context setups can use the registered `IScheduler`. Save and commit through `IUnitOfWork` using the same scoped DbContext, then call `IOutboxDispatcher.FlushAsync`; scheduling alone does not commit changes.
The adapter uses typed DI registrations and introduces no runtime reflection or code generation; full Native AOT support remains limited by Wolverine and EF Core.

### Recurring Commands

Register periodic `ICommand<Result>` messages by command type, without a separate options class:

```csharp
using PANiXiDA.Core.Application.Messaging.Mediator.Contracts;
using PANiXiDA.Core.ResultPattern;

public sealed record CleanupExpiredItemsCommand : ICommand<Result>;
```

```json
{
  "Messaging": {
    "Schedules": {
      "CleanupExpiredItemsCommand": {
        "Name": "cleanup-expired-items",
        "CronExpression": "*/15 * * * *"
      }
    }
  }
}
```

```csharp
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.DependencyInjection;

builder.Services.AddWolverineMediator<AppDbContext>();

builder.Host.UseWolverineMediator<AppDbContext>(
    builder.Configuration.GetConnectionString("PostgreSqlConnectionString")!,
    builder.Configuration,
    configureKafka: null,
    configureRequestBehaviors: null,
    configureSchedules: schedules => schedules.AddRecurringCommand<CleanupExpiredItemsCommand>(),
    discoveryAssemblies: typeof(CleanupExpiredItemsHandler).Assembly);
```

Each occurrence creates a new command and runs its ordinary handler through the transaction/outbox pipeline.
For a command with an occurrence-time constructor, use `AddRecurringCommand<MyCommand>(time => new MyCommand(time))`.
`Enabled` defaults to `true`, and `TimeZoneId` to `UTC`. Invalid enabled settings raise `OptionsValidationException`
during host construction. Keep `Name` stable and unique within the application.

An optional `parentSectionName` selects another parent section. The typed `AddRecurringCommand<TOption, TCommand>(factory)`
overload binds the section named after `TOption`. Both APIs work with modules and Kafka.
The first enabled schedule requires updating Wolverine's message-store schema. See [Wolverine recurring messages](https://wolverinefx.net/guide/messaging/recurring.html).

## Persistence metrics

Both `UseWolverineMediator` registration styles automatically sample the main PostgreSQL
message store once a minute after host startup. The `Wolverine:Persistence` meter is
included by `PANiXiDA.Core.Observability`'s existing `Wolverine*` subscription.

| Instrument | Unit | Meaning |
| --- | --- | --- |
| `wolverine.persistence.dead_letters` | `{message}` | Current DLQ rows, including rows marked for replay until they are removed |
| `wolverine.persistence.dead_letter.oldest_age` | `s` | Age of the oldest DLQ message from its original `sent_at`, not residence time in the DLQ |
| `wolverine.persistence.scheduled.due` | `{message}` | Scheduled inbox rows whose execution time has arrived |
| `wolverine.persistence.scheduled.overdue` | `s` | Delay of the oldest due inbox row; future and handled rows are excluded |
| `wolverine.persistence.recurring.paused` | `{schedule}` | Durable pause state of each currently registered recurring schedule |
| `wolverine.persistence.recurring.overdue` | `s` | Delay past the recorded next occurrence of an unpaused recurring schedule |

Only recurring metrics have a `schedule.name` dimension, taken from code/configuration.
There are no message IDs, payloads, exception texts, addresses, or connection details in these
measurements. Queue reads are SQL aggregates using the existing Wolverine connection pool;
the poll has a 15-second deadline and queries have a 10-second command timeout.
No schema changes or message processing are performed by the collector.

An empty measured queue reports zero. Before the first successful poll, after a failure,
or after two minutes without a new snapshot, observations are omitted, not replaced with zero.
A DLQ containing unknown send timestamps omits its age. Paused schedules and schedules without
a recorded next occurrence omit overdue age. Recurring state is not business-job success:
it only describes publication of the next occurrence. Future recurring occurrences and
`IScheduler` commands/events share Wolverine's scheduled inbox.

Built-in `wolverine-inbox-count`, `wolverine-outbox-count`, `wolverine-scheduled-count`, and
the `wolverine-dead-letter-queue` arrival counter remain available. Use `max` across replicas
for shared-store gauges; sum per-instance counter increases. Do not infer current DLQ size
from the arrival counter because replay, deletion, and expiration decrease the inventory.
This collector covers the shared main store configured by this package, not additional tenant stores.

## Kafka Topics

Register Kafka routes by domain event type. Options are read from `Messaging:Kafka`,
`Messaging:Producers:<EventType>`, and `Messaging:Consumers:<EventType>`:

```csharp
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.DependencyInjection;

builder.Services.AddWolverineMediator<AppDbContext>();

builder.Host.UseWolverineMediator<AppDbContext>(
    builder.Configuration.GetConnectionString("PostgreSqlConnectionString")!,
    builder.Configuration,
    options =>
    {
        options.AddKafkaBroker();
        options.AddProducer<UserCreated>();
        options.AddConsumer<UserCreated>();
    },
    typeof(UserCreatedHandler).Assembly);
```

```json
{
  "Messaging": {
    "Kafka": {
      "BootstrapServers": "localhost:9092"
    },
    "Producers": {
      "UserCreated": {
        "TopicName": "users.created"
      }
    },
    "Consumers": {
      "UserCreated": {
        "TopicName": "users.created",
        "ConsumerGroupId": "users-service",
        "AutoOffsetReset": "ByDuration",
        "AutoOffsetResetDuration": "1.00:00:00"
      }
    }
  }
}
```

Wolverine 7 uses Dekaf and KIP-848. Consumers require Kafka 4.0 or later.
The broker controls heartbeat intervals, session timeouts and partition assignment.

A consumer resumes from its committed offset when available. `AutoOffsetReset` selects a starting point for a partition
without a usable offset. Omit the setting to inherit the broker configuration. Dekaf defaults to `Latest`.

| Policy | Starting point |
| --- | --- |
| `Earliest` | First retained record |
| `Latest` | End of the partition, skipping existing records |
| `None` | Report an error when the offset is unavailable |
| `ByDuration` | First record at or after the current UTC time minus `AutoOffsetResetDuration` |

Set `AutoOffsetResetDuration` only when using `ByDuration`. This policy requires a non-negative `TimeSpan`.
The resulting start time must be on or after January 1, 1970 UTC.
The example above looks back one day. Changing this setting does not rewind a group with committed offsets.

Broker registration keeps the 6.x `ConsistentRandom` partitioner for keyed records. If you supply separate topic-level producer options, choose the partitioner there as well.
Custom Wolverine configuration callbacks receive Wolverine 7 options. Idempotent producers require `Acks.All`.

Producers use the durable outbox; consumers use the durable inbox. Events without a Kafka producer remain in-process.
For named brokers, set the same `BrokerName` in broker and route settings. Custom configuration paths are supported:

```csharp
options.AddKafkaBroker("External:Kafka");
options.AddProducer<UserCreated>("External:Producers");
options.AddConsumer<UserCreated>("External:Consumers");
```

`AddKafkaBroker<TOption>()`, `AddKafkaProducer<TOption, TEvent>()`, and
`AddKafkaConsumer<TOption, TEvent>()` bind sections named after their option types.

The bundled generator binds Kafka and recurring-command options without reflection. Registration calls and configuration keys stay unchanged.
It supports accessible concrete models, nested objects, records, collections, public `init`/`required` properties, defaults, inheritance and `ConfigurationKeyName`.
Binders from the options' declaring assembly are reused by consumers.
Calls made before generated module initialization completes locate the generated registrar through assembly attributes; property binding still uses generated code.

Requirements and limits:

- Keep analyzer assets enabled. These registrations need no additional attributes, setup or `EnableConfigurationBindingGenerator` flag.
  Applications may enable Microsoft's generator for other configuration binding calls; both generators can coexist.
- The binder supports standard collection interfaces and `IConfigurationSection`.
- Runtime subtypes and configured abstract framework members (such as `CultureInfo.Calendar`) throw `NotSupportedException`.
- Dictionary keys support strings, enums and integer types from `sbyte`/`byte` to `long`/`ulong`. `ISet<T>`/`IReadOnlySet<T>` bind strings and enums; concrete collections such as `HashSet<int>` also support other element types.
- Custom `TypeConverter` types must be accessible, with a public parameterless or `System.Type` constructor; Native AOT publishing also requires their implementations to support trimming/Native AOT.

These model restrictions apply to regular builds as well as Native AOT; there is no reflection-based binding fallback.
Generated option binding has been validated with Native AOT. Full Native AOT support for the mediator is not currently provided because it still uses Wolverine runtime compilation and EF Core.

## EF Core Storage

Register the write DbContext with its usual provider and options. The package adds Wolverine EF Core mappings for the context passed to `AddWolverineMediator<TDbContext>()` or for each context passed to `AddModule<TDbContext>()`.

EF Core batches pending envelope inserts with business changes during the same `SaveChangesAsync` call. The batch belongs to that write DbContext. Each module's DbContext saves its own changes into the same Wolverine message store.

The runtime envelope mappings use the configured Wolverine schema. Wolverine managed resources own the tables. The mappings exclude them from EF Core migrations.

### Dead Letter Expiration

Both single-context and modular registrations enable automatic expiration of database-backed dead letters after seven days. Wolverine assigns the expiration when a message enters the dead letter store: it uses the message's `DeliverBy` value when present, otherwise the current time plus seven days. Its background durability agent permanently deletes expired messages; cleanup is periodic, not immediate at the expiration time.

Applications can override the retention period or disable expiration by configuring Wolverine after `UseWolverineMediator`:

```csharp
using Wolverine;

builder.Services.ConfigureWolverine(options =>
{
    options.Durability.DeadLetterQueueExpirationEnabled = true;
    options.Durability.DeadLetterQueueExpiration = TimeSpan.FromDays(14);
});
```

Set `DeadLetterQueueExpirationEnabled` to `false` to disable automatic cleanup. These settings apply to database-backed dead letters, not native broker dead letter queues. Existing rows without an expiration timestamp are not backfilled by this configuration change.

## Behavior

Commands and queries are invoked in-process through Wolverine and PANiXiDA request contracts.

Domain events are published through `IEventBus`. By default, Wolverine dispatches them to local handlers. When a Kafka producer is registered for the event type, the same event is also routed to the configured Kafka topic through durable outbox.

Kafka consumers use durable inbox and map incoming topic messages to the configured event type with `DefaultIncomingMessage<TEvent>()`.

## Message Behaviors

The default behavior registration order is shown below. Behaviors are applied only
when their generic constraints are satisfied.

```text
before:  AuthorizationBehavior (handlers implementing IRequireAuthorization)
before:  ValidationBehavior
before:  BeginTransactionBehavior
after:   PublishDomainEventsBehavior
after:   SaveChangesBehavior
after:   CommitTransactionBehavior
after:   FlushOutgoingMessagesBehavior
finally: CleanupTransactionBehavior
finally: ConcurrencyExceptionBehavior
```

The modular overload activates module routing before authorization and releases it after transaction cleanup, before concurrency handling.

Requests use `IRequestHandler<TRequest, TResult>`; events use `IEventHandler<TEvent>`.
Both share `configureRequestBehaviors` and the `IBeforeMessageBehavior<TMessage>`,
`IAfterMessageBehavior<TMessage, TResult>`, and `IFinallyMessageBehavior<TMessage, TResult>` contracts.
Generic constraints determine applicability; behavior-specific rules stay inside the behavior.

Before implementations support `<TMessage>`, `<TMessage, TResult>`, or `<TMessage, TResult, THandler>`;
After/Finally support the latter two forms. The generator binds these parameters to the message and handler.

Native handlers use an internal `Result` and preserve returned cascading messages, including `Task<T>` and
`ValueTask<T>`. Domain events are published before Wolverine commits; failed results become exceptions
after finally behaviors, preserving rollback and retries.

Implement `IRequireAuthorization` from `PANiXiDA.Core.Application.Authentication.Abstractions`
on a handler to require authentication. Its static `AllPermissions` requires every listed
permission; nonempty `AnyPermissions` requires at least one. Empty collections require
authentication only. Unmarked handlers skip authorization and do not need `ICurrentUser`.
Register a trusted `ICurrentUser` implementation for protected handlers; the HTTP package
provides one for HTTP requests, while background consumers must supply their own.
Unauthorized/Forbidden results stop processing before validation, transactions, and the
handler. Queries use authorization and validation without command transaction/outbox behaviors.

A failed before behavior skips the remaining before behaviors and the handler.
After behaviors still run with the failure result, and Finally receives that same result.
If processing throws, Finally receives the exception and the last produced result
(or null if no result was produced). Finally behaviors run in registration order,
including when an earlier Finally behavior throws. `FinallyAsync` returns `Task<Result?>`;
custom behaviors must return the current result or a replacement. Untyped failures are
converted to the declared `Result<T>` before the next behavior; existing failures are preserved.

`ConcurrencyExceptionBehavior` converts direct Application `ConcurrencyException` failures
to `Error.Conflict` only after all cleanup succeeds. Other exceptions and cleanup failures
remain unhandled. For background requests, this conversion completes processing without
exception-based retries; remove the behavior if conflicts should trigger retries.

Unhandled processing exceptions and Finally failures are preserved. A single exception is
rethrown unchanged, including its stack trace and cancellation semantics. Multiple
failures are reported in an `AggregateException`. Existing aggregates remain intact;
the original processing exception is not added again if cleanup rethrows it or a
cleanup aggregate already contains it. Separate cleanup failures are retained even
when behaviors throw the same exception instance. Every Finally behavior receives
the original processing exception, not failures from preceding Finally behaviors.
Constructor failures are collected as well, and do not prevent subsequent Finally
behaviors from running.

Validators are discovered from the same assemblies passed to `UseWolverineMediator<TDbContext>()` for handler discovery.

Generated bindings support NativeAOT; the complete adapter still uses Wolverine runtime compilation.

The bundled source generator prepares message behavior metadata and scoped
FluentValidation registrations. Keep analyzer assets enabled in the host and reference
the assemblies passed to `AddModule` or `UseWolverineMediator`. Requests, behaviors,
validators, and validated types must be accessible to generated code, normally
`public` for referenced assemblies. Internal validators require the generator in
their declaring project. No additional registration calls, attributes, partial
declarations, or code-generation commands are required.

Message behavior metadata is initialized by generated static methods with at most
256 registrations each. Automatically generated dispatcher levels preserve registration
order and contain at most 256 calls per method.

Missing validator registrations fail explicitly at startup without reflection scanning.
Validators within each discovery assembly are registered in deterministic type-name order.
Rebuild and republish the host together with changed discovery assemblies to regenerate
their validator registrations.

Custom behaviors can be appended or inserted before or after any behavior in the same stage:

```csharp
using PANiXiDA.Core.Application.Messaging.Mediator.Behaviors;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Behaviors;

builder.Host.UseWolverineMediator<AppDbContext>(
    builder.Configuration.GetConnectionString("PostgreSqlConnectionString")!,
    behaviors =>
    {
        behaviors.Before.InsertAfter(
            typeof(AuditRequestStartBehavior<,,>),
            typeof(AuthorizationBehavior<,,>));

        behaviors.After.InsertBefore(
            typeof(AuditRequestResultBehavior<,>),
            typeof(CommitTransactionBehavior<,,>));

        behaviors.Finally.InsertAfter(
            typeof(ReleaseRequestLockBehavior<,>),
            typeof(CleanupTransactionBehavior<,,>));
    },
    typeof(CreateUserHandler).Assembly);
```

The same behavior configuration can be combined with Kafka topology registration:

```csharp
builder.Host.UseWolverineMediator<AppDbContext>(
    builder.Configuration.GetConnectionString("PostgreSqlConnectionString")!,
    builder.Configuration,
    kafka =>
    {
        kafka.AddKafkaBroker<MainKafkaBrokerOption>();
        kafka.AddKafkaProducer<UserCreatedKafkaProducerOption, UserCreated>();
    },
    behaviors =>
    {
        behaviors.After.InsertBefore(
            typeof(AuditRequestResultBehavior<,>),
            typeof(FlushOutgoingMessagesBehavior<,>));
    },
    typeof(UserCreatedHandler).Assembly);
```

## Development

```bash
dotnet restore
dotnet format
dotnet build --configuration Release
dotnet test --configuration Release
```

### Continuous integration

Every pull request and push to `main` runs formatting, tests, and mandatory
SonarQube analysis. Publishing from `main` starts only after the SonarQube
Quality Gate succeeds.

## Project Structure

The NuGet package supplies the Roslyn source generators, analyzer, IDE code fix and
their shared library under `analyzers/dotnet/cs`. Wolverine's
`dotnet run -- codegen write` command runs separately in the application host.

```text
.
├── src/
│   ├── Generators/
│   │   ├── PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Analyzers/
│   │   ├── PANiXiDA.Core.Infrastructure.Messaging.Wolverine.CodeFixes/
│   │   ├── PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared/
│   │   └── PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators/
│   └── PANiXiDA.Core.Infrastructure.Messaging.Wolverine/
├── tests/
│   ├── Generators/
│   │   ├── PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Analyzers.UnitTests/
│   │   ├── PANiXiDA.Core.Infrastructure.Messaging.Wolverine.CodeFixes.UnitTests/
│   │   └── PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests/
│   ├── PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests/
│   ├── PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Tests.SecondModule/
│   └── PANiXiDA.Core.Infrastructure.Messaging.Wolverine.UnitTests/
├── Directory.Build.props
├── Directory.Build.targets
├── Directory.Packages.props
├── global.json
├── version.json
├── icon.png
├── LICENSE
└── README.md
```

## License

This project is licensed under the Apache-2.0 license.

See the [LICENSE](LICENSE) file for details.
