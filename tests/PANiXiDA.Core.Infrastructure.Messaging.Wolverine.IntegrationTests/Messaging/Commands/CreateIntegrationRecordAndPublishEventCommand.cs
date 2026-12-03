namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.IntegrationTests.Messaging.Commands;

public sealed record CreateIntegrationRecordAndPublishEventCommand(
    Guid Id,
    string Name,
    int EventCount = 1) : ICommand<Result>
{
    public CreateIntegrationRecordAndPublishEventCommand() : this(Guid.NewGuid(), "parameterless-command")
    {
    }
}
