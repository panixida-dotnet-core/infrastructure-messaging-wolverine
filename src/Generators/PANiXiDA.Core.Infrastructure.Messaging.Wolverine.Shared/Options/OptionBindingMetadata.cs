using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared.Options;

internal static class OptionBindingMetadata
{
    internal const string AssemblyMetadataAttribute = "System.Reflection.AssemblyMetadataAttribute";
    internal const string GeneratedBinderKey = "PANiXiDA.Wolverine.GeneratedOptionBinder";
    internal const int KeyArgument = 0;
    internal const int ValueArgument = 1;
    private const int ArgumentCount = 2;

    internal static bool HasGeneratedBinder(INamedTypeSymbol type, INamedTypeSymbol? metadataAttribute)
    {
        return type.ContainingAssembly.GetAttributes().Any(attribute =>
            SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, metadataAttribute) &&
            attribute.ConstructorArguments.Length == ArgumentCount &&
            attribute.ConstructorArguments[KeyArgument].Value as string == GeneratedBinderKey &&
            attribute.ConstructorArguments[ValueArgument].Value as string == type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
    }
}
