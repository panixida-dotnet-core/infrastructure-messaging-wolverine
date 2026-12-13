using Microsoft.CodeAnalysis;

using TypeSubstitutions = System.Collections.Generic.Dictionary<Microsoft.CodeAnalysis.ITypeParameterSymbol, Microsoft.CodeAnalysis.ITypeSymbol>;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionTypeDiscovery
{
    private void VisitCallbacks(INamedTypeSymbol type)
    {
        Func<ISymbol, IMethodSymbol?[]> callbacks = CallbackMethods;
        var implementations = type.AllInterfaces.SelectMany(contract => contract.GetMembers())
            .Select(type.FindImplementationForInterfaceMember).OfType<ISymbol>()
            .SelectMany(callbacks).OfType<IMethodSymbol>();
        var bases = DispatchContracts(type).Where(contract => contract.TypeKind != TypeKind.Interface).Concat([type]);
        var virtuals = bases.SelectMany(contract => contract.GetMembers()).SelectMany(callbacks).OfType<IMethodSymbol>()
            .Where(method => method.IsVirtual || method.IsOverride);
        var substitutions = new TypeSubstitutions(SymbolEqualityComparer.Default);
        foreach (var method in implementations.Concat(virtuals).Concat(type.InstanceConstructors).Distinct<IMethodSymbol>(SymbolEqualityComparer.Default))
        {
            VisitMethod(method, substitutions);
        }
    }

    private static IMethodSymbol?[] CallbackMethods(ISymbol member)
        => member switch
        {
            IMethodSymbol method => [method],
            IPropertySymbol property => [property.GetMethod, property.SetMethod],
            IEventSymbol @event => [@event.AddMethod, @event.RemoveMethod],
            _ => [],
        };

    private static IEnumerable<INamedTypeSymbol> DispatchContracts(INamedTypeSymbol type)
    {
        foreach (var contract in type.AllInterfaces)
        {
            yield return contract.OriginalDefinition;
        }
        for (var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
        {
            yield return baseType;
        }
    }

    private void VisitDispatchCall(IMethodSymbol method, TypeSubstitutions substitutions)
    {
        var contract = (INamedTypeSymbol)Substitute(method.ContainingType!, substitutions);
        var arguments = method.TypeArguments.Select(argument => Substitute(argument, substitutions)).ToArray();
        if (ContainsTypeParameter(contract) || arguments.Any(argument => ContainsTypeParameter(argument)))
        {
            return;
        }

        var declaration = FindDeclaration(contract, method);
        var call = arguments.Length == 0 ? declaration : declaration.Construct(arguments);
        TrackDispatch(contract.TypeKind == TypeKind.Interface ? contract.OriginalDefinition : contract, call);
    }

    private void TrackDispatch(INamedTypeSymbol contract, IMethodSymbol call)
    {
        var dispatch = GetDispatch(contract);
        if (dispatch.Calls.Add(call))
        {
            foreach (var implementation in dispatch.Implementations.ToArray())
            {
                VisitImplementations(implementation, call);
            }
        }
    }

    private static IMethodSymbol FindDeclaration(INamedTypeSymbol type, IMethodSymbol method)
        => type.GetMembers(method.Name).OfType<IMethodSymbol>()
            .First(candidate => SymbolEqualityComparer.Default.Equals(candidate.OriginalDefinition, method.OriginalDefinition));

    private MethodDispatch GetDispatch(INamedTypeSymbol contract)
    {
        if (!methodDispatches.TryGetValue(contract, out var dispatch))
        {
            dispatch = new MethodDispatch();
            methodDispatches.Add(contract, dispatch);
        }
        return dispatch;
    }

    private void VisitImplementations(INamedTypeSymbol type, IMethodSymbol call)
    {
        foreach (var implementation in FindImplementations(type, call))
        {
            var method = call.Arity == 0 ? implementation : implementation.Construct([.. call.TypeArguments]);
            VisitMethod(method, new TypeSubstitutions(SymbolEqualityComparer.Default));
        }
    }

    private static ISymbol DispatchDefinition(IMethodSymbol method) => method.AssociatedSymbol switch
    {
        IPropertySymbol property => property.PartialImplementationPart ?? property,
        IEventSymbol @event => @event.PartialImplementationPart ?? @event,
        _ => method.PartialImplementationPart ?? method,
    };

    private IEnumerable<IMethodSymbol> FindImplementations(INamedTypeSymbol type, IMethodSymbol call)
    {
        var declaringType = call.ContainingType!;
        if (declaringType.TypeKind == TypeKind.Interface)
        {
            return type.AllInterfaces
                .Where(contract => SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, declaringType.OriginalDefinition) &&
                    compilation.ClassifyCommonConversion(contract, declaringType).IsImplicit)
                .Select(contract => type.FindImplementationForInterfaceMember(FindDeclaration(contract, call)))
                .OfType<IMethodSymbol>();
        }

        for (var current = type; !SymbolEqualityComparer.Default.Equals(current, declaringType); current = current.BaseType!)
        {
            var implementation = current.GetMembers(call.Name).OfType<IMethodSymbol>()
                .FirstOrDefault(candidate => Overrides(candidate, call));
            if (implementation is not null)
            {
                return [implementation];
            }
        }
        return [];
    }

    private static bool Overrides(IMethodSymbol candidate, IMethodSymbol call)
    {
        for (var overridden = candidate.OverriddenMethod; overridden is not null; overridden = overridden.OverriddenMethod)
        {
            if (SymbolEqualityComparer.Default.Equals(overridden, call.ConstructedFrom))
            {
                return true;
            }
        }
        return false;
    }

    private sealed class MethodDispatch
    {
        internal HashSet<IMethodSymbol> Calls { get; } = new(SymbolEqualityComparer.Default);
        internal HashSet<INamedTypeSymbol> Implementations { get; } = new(SymbolEqualityComparer.Default);
    }
}
