using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared.Symbols;

internal static class TypeDiscovery
{
    internal static bool HasTypeParameters(INamedTypeSymbol type)
    {
        return type.Arity > 0 || type.ContainingType is not null && HasTypeParameters(type.ContainingType);
    }

    internal static IEnumerable<INamedTypeSymbol> EnumerateTypes(INamespaceOrTypeSymbol container)
    {
        foreach (var member in container.GetMembers().OrderBy(member => member.MetadataName, StringComparer.Ordinal))
        {
            if (member is INamedTypeSymbol type)
            {
                yield return type;
            }

            if (member is INamespaceOrTypeSymbol nested)
            {
                foreach (var child in EnumerateTypes(nested))
                {
                    yield return child;
                }
            }
        }
    }
}
