using JasperFx.Resources;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Npgsql;

using PANiXiDA.Core.Application.Authentication.Abstractions;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.DependencyInjection;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Database;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Diagnostics;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Messaging.Support;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Transactions;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Tests.SecondModule.Database;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Tests.SecondModule.Messaging.Commands;

using Testcontainers.PostgreSql;

using Wolverine;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Fixtures;

public sealed class PostgreSqlContainerFixture : IAsyncLifetime
{
    private PostgreSqlContainer? container;
    private bool isStarted;
    private string? databaseConnectionString;

    public ValueTask InitializeAsync()
    {
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (container is not null)
        {
            await container.DisposeAsync();
        }
    }

    public async Task<WolverineIntegrationApp> CreateApplicationAsync(
        IConfiguration? configuration = null,
        Action<WolverineKafkaConfiguration>? configureKafka = null,
        Action<WolverineRequestBehaviorConfiguration>? configureRequestBehaviors = null,
        bool useModuleRouting = false,
        bool resetDatabase = true,
        Action<WolverineScheduleConfiguration>? configureSchedules = null,
        Action<WolverineOptions>? configureWolverine = null,
        DbCommandInterceptor? commandInterceptor = null)
    {
        container ??= new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("wolverine_integration_tests")
            .WithUsername("postgres")
            .WithPassword("postgres")
            .Build();

        if (!isStarted)
        {
            await container.StartAsync();
            isStarted = true;
        }

        if (resetDatabase || databaseConnectionString is null)
        {
            databaseConnectionString = await CreateDatabaseAsync(container.GetConnectionString(), useModuleRouting);
        }

        var connectionString = databaseConnectionString;
        var journal = new IntegrationTestJournal();

        void ConfigureDbContext(DbContextOptionsBuilder options)
        {
            options.UseNpgsql(connectionString);
            if (commandInterceptor is not null)
            {
                options.AddInterceptors(commandInterceptor);
            }
        }

        var hostBuilder = Host
            .CreateDefaultBuilder()
            .ConfigureServices(services =>
            {
                services.AddSingleton(journal);
                services.AddSingleton<ICurrentUser, IntegrationCurrentUser>();

                services.AddDbContext<IntegrationDbContext>(ConfigureDbContext);

                services.AddScoped<
                    IUnitOfWork,
                    IntegrationUnitOfWork<IntegrationDbContext>>();
                services.AddKeyedScoped<
                    IUnitOfWork,
                    IntegrationUnitOfWork<IntegrationDbContext>>(
                    typeof(IntegrationDbContext));
                services.AddScoped<IAggregateTracker, TestAggregateTracker>();

                if (useModuleRouting)
                {
                    services.AddDbContext<SecondModuleDbContext>(ConfigureDbContext);
                    services.AddKeyedScoped<
                        IUnitOfWork,
                        IntegrationUnitOfWork<SecondModuleDbContext>>(
                        typeof(SecondModuleDbContext));
                }
                else
                {
                    services.AddWolverineMediator<IntegrationDbContext>();
                }
            });

        if (useModuleRouting)
        {
            static void configureModules(WolverineModuleConfiguration modules)
            {
                modules
                    .AddModule<IntegrationDbContext>(
                        typeof(PostgreSqlContainerFixture).Assembly)
                    .AddModule<SecondModuleDbContext>(
                        typeof(CreateSecondModuleRecordCommand).Assembly);
            }

            if (configureSchedules is not null)
            {
                hostBuilder.UseWolverineMediator(
                    connectionString,
                    configuration ?? new ConfigurationManager(),
                    configureModules,
                    configureKafka,
                    configureRequestBehaviors,
                    configureSchedules);
            }
            else if (configureKafka is null)
            {
                hostBuilder.UseWolverineMediator(
                    connectionString,
                    configureModules,
                    configureRequestBehaviors);
            }
            else
            {
                hostBuilder.UseWolverineMediator(
                    connectionString,
                    configuration ?? new ConfigurationManager(),
                    configureModules,
                    configureKafka,
                    configureRequestBehaviors);
            }
        }
        else if (configureSchedules is not null)
        {
            hostBuilder.UseWolverineMediator<IntegrationDbContext>(
                connectionString,
                configuration ?? new ConfigurationManager(),
                configureKafka,
                configureRequestBehaviors,
                configureSchedules,
                typeof(PostgreSqlContainerFixture).Assembly);
        }
        else if (configureKafka is null && configureRequestBehaviors is null)
        {
            hostBuilder.UseWolverineMediator<IntegrationDbContext>(
                connectionString,
                typeof(PostgreSqlContainerFixture).Assembly);
        }
        else if (configureKafka is null)
        {
            hostBuilder.UseWolverineMediator<IntegrationDbContext>(
                connectionString,
                configureRequestBehaviors,
                typeof(PostgreSqlContainerFixture).Assembly);
        }
        else if (configureRequestBehaviors is null)
        {
            hostBuilder.UseWolverineMediator<IntegrationDbContext>(
                connectionString,
                configuration ?? new ConfigurationManager(),
                configureKafka,
                typeof(PostgreSqlContainerFixture).Assembly);
        }
        else
        {
            hostBuilder.UseWolverineMediator<IntegrationDbContext>(
                connectionString,
                configuration ?? new ConfigurationManager(),
                configureKafka,
                configureRequestBehaviors,
                typeof(PostgreSqlContainerFixture).Assembly);
        }

        if (configureWolverine is not null)
        {
            hostBuilder.ConfigureServices(services => services.ConfigureWolverine(configureWolverine));
        }

        hostBuilder.UseResourceSetupOnStartup(StartupAction.SetupOnly);

        var host = await hostBuilder.StartAsync();

        return new WolverineIntegrationApp(
            host,
            journal,
            connectionString);
    }

    private static async Task<string> CreateDatabaseAsync(string adminConnectionString, bool includeSecondModule)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var databaseName = $"integration_{Guid.NewGuid():N}";
        await using var admin = new NpgsqlConnection(adminConnectionString);
        await admin.OpenAsync(cancellationToken);
        await using var create = new NpgsqlCommand($"CREATE DATABASE {databaseName}", admin);
        await create.ExecuteNonQueryAsync(cancellationToken);

        var connectionString = new NpgsqlConnectionStringBuilder(adminConnectionString)
        {
            Database = databaseName
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<IntegrationDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        await using var dbContext = new IntegrationDbContext(options);
        await dbContext.GetService<IRelationalDatabaseCreator>().CreateTablesAsync(cancellationToken);

        if (!includeSecondModule)
        {
            return connectionString;
        }

        var secondModuleOptions =
            new DbContextOptionsBuilder<SecondModuleDbContext>()
                .UseNpgsql(connectionString)
                .Options;

        await using var secondModuleDbContext =
            new SecondModuleDbContext(secondModuleOptions);
        var databaseCreator = secondModuleDbContext
            .GetService<IRelationalDatabaseCreator>();

        await databaseCreator.CreateTablesAsync(cancellationToken);
        return connectionString;
    }
}
