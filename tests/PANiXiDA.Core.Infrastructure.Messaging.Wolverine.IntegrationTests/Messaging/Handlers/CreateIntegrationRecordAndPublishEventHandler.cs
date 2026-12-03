using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Database;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Database.Entities;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Diagnostics;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Messaging.Commands;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Messaging.Events;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Messaging.Handlers;

public sealed class CreateIntegrationRecordAndPublishEventHandler(
    IntegrationDbContext dbContext,
    IEventBus eventBus,
    IntegrationTestJournal journal) : ICommandHandler<CreateIntegrationRecordAndPublishEventCommand, Result>, IRequireTransaction
{
    public async Task<Result> HandleAsync(
        CreateIntegrationRecordAndPublishEventCommand command,
        CancellationToken cancellationToken)
    {
        journal.Add("handler.command");

        dbContext.Records.Add(new IntegrationRecord
        {
            Id = command.Id,
            Name = command.Name,
        });


        for (var i = 0; i < command.EventCount; i++)
        {
            await eventBus.PublishAsync(
                new IntegrationDomainEvent(command.Id, command.Name),
                cancellationToken);
        }

        return Result.Success();
    }
}
