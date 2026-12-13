using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Fixtures;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Wolverine;

using Wolverine;
using Wolverine.RDBMS;
using Wolverine.Runtime;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests;

public sealed class MessageStoreMigrationIntegrationTests(PostgreSqlContainerFixture fixture)
    : IClassFixture<PostgreSqlContainerFixture>
{
    [Fact(DisplayName = "Restart preserves inbox data and indexes added by a newer message store")]
    public async Task RestartShouldPreserveUnknownInboxColumnAndIndex()
    {
        const string inbox = WolverineStorageConstants.IncomingEnvelopesTable;
        const string index = "idx_inbox_future_group";
        var token = TestContext.Current.CancellationToken;

        await using (var app = await StartHostAsync(resetDatabase: true))
        {
            await using var setup = GetStore(app).CreateCommand($"""
                alter table {inbox} add column future_group text;
                create index {index} on {inbox} (future_group);
                insert into {inbox} (id, status, owner_id, body, message_type, received_at, execution_time, future_group)
                values (gen_random_uuid(), 'Scheduled', 0, '\x00', 'test', 'local://test', now() + interval '1 day', 'orders');
                """);
            await setup.ExecuteNonQueryAsync(token);
        }

        await using var restarted = await StartHostAsync(resetDatabase: false);
        await using var check = GetStore(restarted).CreateCommand($"""
            select future_group from {inbox}
            where status = 'Scheduled' and to_regclass('{WolverineStorageConstants.Schema}.{index}') is not null
            """);
        (await check.ExecuteScalarAsync(token)).ShouldBe("orders");
    }

    private Task<WolverineIntegrationApp> StartHostAsync(bool resetDatabase) =>
        fixture.CreateApplicationAsync(
            resetDatabase: resetDatabase,
            configureWolverine: options => options.Durability.Mode = DurabilityMode.MediatorOnly);

    private static MessageDatabase<NpgsqlConnection> GetStore(WolverineIntegrationApp app) =>
        (MessageDatabase<NpgsqlConnection>)app.Host.Services.GetRequiredService<IWolverineRuntime>().Storage;
}
