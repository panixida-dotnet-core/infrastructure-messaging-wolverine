using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Behaviors;

public sealed partial class RequestBehaviorMetadataGenerator
{
    private const string TaskType = "System.Threading.Tasks.Task`1";
    private const string ValueTaskType = "System.Threading.Tasks.ValueTask`1";
    private const int RequestResultTypeArgument = 0;

    private static HashSet<INamedTypeSymbol> DiscoverTypes(
        CSharpCompilation compilation,
        IAssemblySymbol[] assemblies,
        CancellationToken token)
    {
        var types = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var assembly in assemblies)
        {
            foreach (var type in EnumerateTypes(assembly.GlobalNamespace))
            {
                token.ThrowIfCancellationRequested();
                if (CanReference(compilation, type))
                {
                    types.Add(type);
                }
            }
        }

        return types;
    }

    private static HashSet<INamedTypeSymbol> AddReferencedTypes(
        CSharpCompilation compilation,
        HashSet<INamedTypeSymbol> types,
        IAssemblySymbol[] assemblies,
        ImmutableArray<ImmutableArray<INamedTypeSymbol>> referencedTypes)
    {
        var explicitlyReferenced = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var referencedType in referencedTypes.SelectMany(item => item))
        {
            var type = referencedType.IsUnboundGenericType ? referencedType.OriginalDefinition : referencedType;
            if (CanReference(compilation, type) &&
                (!HasTypeParameter(type) || SymbolEqualityComparer.Default.Equals(type, type.OriginalDefinition)))
            {
                types.Add(type);
                if (assemblies.Any(assembly =>
                        SymbolEqualityComparer.Default.Equals(assembly, type.ContainingAssembly)))
                {
                    explicitlyReferenced.Add(type);
                }
            }
        }

        return explicitlyReferenced;
    }

    private static HashSet<(INamedTypeSymbol Request, INamedTypeSymbol Result)> FindRequestPairs(
        CSharpCompilation compilation,
        HashSet<INamedTypeSymbol> types,
        INamedTypeSymbol requestContract,
        INamedTypeSymbol messageContract,
        INamedTypeSymbol resultBase)
    {
        var pairs = new HashSet<(INamedTypeSymbol Request, INamedTypeSymbol Result)>(new RequestPairComparer());
        foreach (var type in types.Where(type => !HasTypeParameter(type) && !type.IsUnboundGenericType))
        {
            if (IsAssignable(compilation, type, messageContract) &&
                !type.AllInterfaces.Any(contract => SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, requestContract)))
            {
                pairs.Add((type, resultBase));
            }

            foreach (var contract in type.AllInterfaces.Where(item =>
                         SymbolEqualityComparer.Default.Equals(item.OriginalDefinition, requestContract)))
            {
                if (contract.TypeArguments[RequestResultTypeArgument] is INamedTypeSymbol result &&
                    IsAssignable(compilation, result, resultBase))
                {
                    pairs.Add((type, result));
                }
            }

            AddHandlerPairs(compilation, type, requestContract, resultBase, pairs);
        }

        return pairs;
    }

    private static void AddHandlerPairs(
        CSharpCompilation compilation,
        INamedTypeSymbol type,
        INamedTypeSymbol requestContract,
        INamedTypeSymbol resultBase,
        HashSet<(INamedTypeSymbol Request, INamedTypeSymbol Result)> pairs)
    {
        foreach (var method in type.GetMembers().OfType<IMethodSymbol>().Where(method => !method.IsGenericMethod))
        {
            foreach (var request in method.Parameters
                         .Select(parameter => parameter.Type)
                         .OfType<INamedTypeSymbol>()
                         .Where(parameter => parameter.AllInterfaces.Any(contract =>
                             SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, requestContract))))
            {
                foreach (var result in ReturnResults(method.ReturnType, compilation, resultBase))
                {
                    pairs.Add((request, result));
                }
            }
        }
    }

    private static IEnumerable<INamedTypeSymbol> ReturnResults(
        ITypeSymbol type,
        CSharpCompilation compilation,
        INamedTypeSymbol resultBase)
    {
        if (type is not INamedTypeSymbol named)
        {
            yield break;
        }

        if (IsAssignable(compilation, named, resultBase))
        {
            yield return named;
        }
        else if (named.IsTupleType ||
            SymbolEqualityComparer.Default.Equals(
                named.OriginalDefinition,
                compilation.GetTypeByMetadataName(TaskType)) ||
            SymbolEqualityComparer.Default.Equals(
                named.OriginalDefinition,
                compilation.GetTypeByMetadataName(ValueTaskType)))
        {
            foreach (var result in named.TypeArguments.SelectMany(argument =>
                         ReturnResults(argument, compilation, resultBase)))
            {
                yield return result;
            }
        }
    }

    private static IEnumerable<INamedTypeSymbol> EnumerateTypes(INamespaceOrTypeSymbol parent)
    {
        foreach (var member in parent.GetMembers())
        {
            if (member is INamespaceSymbol space)
            {
                foreach (var type in EnumerateTypes(space))
                {
                    yield return type;
                }
            }
            else if (member is INamedTypeSymbol type)
            {
                yield return type;
                foreach (var nested in EnumerateTypes(type))
                {
                    yield return nested;
                }
            }
        }
    }

    private sealed class RequestPairComparer : IEqualityComparer<(INamedTypeSymbol Request, INamedTypeSymbol Result)>
    {
        private const int HashMultiplier = 397;

        public bool Equals(
            (INamedTypeSymbol Request, INamedTypeSymbol Result) x,
            (INamedTypeSymbol Request, INamedTypeSymbol Result) y)
        {
            return SymbolEqualityComparer.Default.Equals(x.Request, y.Request) &&
                SymbolEqualityComparer.Default.Equals(x.Result, y.Result);
        }

        public int GetHashCode((INamedTypeSymbol Request, INamedTypeSymbol Result) value)
        {
            return SymbolEqualityComparer.Default.GetHashCode(value.Request) * HashMultiplier ^
                SymbolEqualityComparer.Default.GetHashCode(value.Result);
        }
    }
}
