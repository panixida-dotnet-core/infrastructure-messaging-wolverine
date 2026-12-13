using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared.Options;

internal static class OptionBindingMetadata
{
    internal const string AssemblyMetadataAttribute = "System.Reflection.AssemblyMetadataAttribute";
    internal const string GeneratedBinderKey = "PANiXiDA.Wolverine.GeneratedOptionBinder";

    internal static bool HasGeneratedBinder(INamedTypeSymbol type, INamedTypeSymbol? metadataAttribute)
    {
        return type.ContainingAssembly.GetAttributes().Any(attribute =>
            SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, metadataAttribute) &&
            attribute.ConstructorArguments.Length == 2 &&
            attribute.ConstructorArguments[0].Value as string == GeneratedBinderKey &&
            attribute.ConstructorArguments[1].Value as string == type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
    }
}
