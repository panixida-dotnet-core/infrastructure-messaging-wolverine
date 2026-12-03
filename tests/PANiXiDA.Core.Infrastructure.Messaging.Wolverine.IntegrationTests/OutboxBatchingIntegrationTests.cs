using Microsoft.EntityFrameworkCore.Diagnostics;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Fixtures;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Messaging.Commands;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Messaging.Events;

using System.Collections.Concurrent;
using System.Data.Common;

using Wolverine.Postgresql;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests;

public sealed class OutboxBatchingIntegrationTests(PostgreSqlContainerFixture fixture)
    : IClassFixture<PostgreSqlContainerFixture>
{
    [Theory(DisplayName = "Outbox messages and business changes are written in one PostgreSQL round trip")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OutboxShouldBatchWritesWithBusinessChanges(bool useModules)
    {
        const int eventCount = 3;
        const string queueName = "batched_outbox";
        var recorder = new InsertCommandRecorder();
        await using var app = await fixture.CreateApplicationAsync(
            useModuleRouting: useModules,
            configureWolverine: options => options.PublishMessage<IntegrationDomainEvent>()
                .ToPostgresqlQueue(queueName)
                .UseDurableOutbox(),
            commandInterceptor: recorder);
        var command = new CreateIntegrationRecordAndPublishEventCommand(
            Guid.NewGuid(),
            "batched",
            EventCount: eventCount);

        var result = await app.ExecuteWithMediatorAsync(
            (mediator, token) => mediator.SendAsync(command, token),
            TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        var sql = recorder.Commands
            .Where(text => text.Contains("integration_records", StringComparison.Ordinal) ||
                text.Contains("wolverine_outgoing_envelopes", StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        sql.ShouldContain("integration_records");
        sql.ShouldContain("wolverine_outgoing_envelopes");
        (await app.CountRecordsAsync(command.Id)).ShouldBe(1);
        await WolverineIntegrationApp.WaitUntilAsync(
            async () => await app.CountRowsAsync($"wolverine_queues.wolverine_queue_{queueName}") == eventCount,
            TimeSpan.FromSeconds(15));
    }

    private sealed class InsertCommandRecorder : DbCommandInterceptor
    {
        public ConcurrentQueue<string> Commands { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            RecordInsert(command);
            return new ValueTask<InterceptionResult<DbDataReader>>(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            RecordInsert(command);
            return new ValueTask<InterceptionResult<int>>(result);
        }

        private void RecordInsert(DbCommand command)
        {
            if (command.CommandText.Contains("INSERT INTO", StringComparison.OrdinalIgnoreCase))
            {
                Commands.Enqueue(command.CommandText);
            }
        }
    }
}
