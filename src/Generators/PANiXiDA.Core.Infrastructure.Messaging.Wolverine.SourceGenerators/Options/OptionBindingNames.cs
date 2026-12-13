using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal static class OptionBindingNames
{
    internal const string Registry = WolverineConventions.GenerationNamespace + ".OptionBindingRegistry";
    internal const string QualifiedRegistry = "global::" + Registry;
    internal const string ParseMethod = QualifiedRegistry + ".Parse";
    internal const string AssemblyMetadata = "[assembly: global::System.Reflection.AssemblyMetadata({0}, {1})]\n";
}
