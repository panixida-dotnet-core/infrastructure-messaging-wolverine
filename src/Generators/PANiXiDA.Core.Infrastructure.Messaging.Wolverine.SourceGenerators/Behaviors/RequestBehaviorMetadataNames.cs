using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Behaviors;

internal static class RequestBehaviorMetadataNames
{
    internal const string Registry = WolverineConventions.GenerationNamespace + ".RequestBehaviorMetadata";
    internal const string QualifiedRegistry = "global::" + Registry;
}
