using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

using TypeSubstitutions = System.Collections.Generic.Dictionary<Microsoft.CodeAnalysis.ITypeParameterSymbol, Microsoft.CodeAnalysis.ITypeSymbol>;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionTypeDiscovery
{
    private const string GetEnumeratorMethod = "GetEnumerator";
    private const string GetAsyncEnumeratorMethod = "GetAsyncEnumerator";
    private const string MoveNextMethod = "MoveNext";
    private const string MoveNextAsyncMethod = "MoveNextAsync";
    private const int SequenceArity = 1;
    private const int DictionaryArity = 2;

    private void VisitExternalArguments(IOperation? operation, TypeSubstitutions substitutions)
    {
        var method = operation switch
        {
            IInvocationOperation invocation => invocation.TargetMethod,
            IObjectCreationOperation creation => creation.Constructor,
            _ => null,
        };
        if (method is null || HasSource(method.OriginalDefinition))
        {
            return;
        }
        var arguments = operation!.ChildOperations.OfType<IArgumentOperation>().ToArray();
        foreach (var argument in arguments)
        {
            VisitExternalInterfaceArgument(argument, substitutions);
        }
        var enumerables = arguments.Where(argument => EnumerableContracts(Substitute(argument.Parameter!.Type, substitutions)).Any());
        foreach (var argument in enumerables)
        {
            foreach (var contract in EnumerableContracts(Substitute(argument.Parameter!.Type, substitutions)))
            {
                VisitExternalEnumerableContract(contract, null, substitutions);
            }
            var value = argument.Value;
            while (value is IConversionOperation conversion)
            {
                value = conversion.Operand;
            }
            if (value.Type is not null && Substitute(value.Type, substitutions) is INamedTypeSymbol source)
            {
                foreach (var contract in EnumerableContracts(source))
                {
                    VisitExternalEnumerableContract(contract, source, substitutions);
                }
            }
        }
    }

    private void VisitExternalInterfaceArgument(IArgumentOperation argument, TypeSubstitutions substitutions)
    {
        var contracts = ArgumentContracts(argument, substitutions).ToArray();
        if (contracts.Length == 0)
        {
            return;
        }
        var value = argument.Value;
        while (value is IConversionOperation conversion)
        {
            value = conversion.Operand;
        }
        var source = value.Type is null ? null : Substitute(value.Type, substitutions) as INamedTypeSymbol;
        foreach (var member in contracts.SelectMany(contract => contract.GetMembers()))
        {
            VisitPatternMember(member, substitutions);
            if (source is not null)
            {
                VisitPatternMember(source.FindImplementationForInterfaceMember(member), substitutions);
            }
        }
    }

    private IEnumerable<INamedTypeSymbol> ArgumentContracts(IArgumentOperation argument, TypeSubstitutions substitutions)
    {
        var parameter = Substitute(argument.Parameter!.Type, substitutions);
        if (parameter is INamedTypeSymbol { TypeKind: TypeKind.Interface } contract)
        {
            return contract.AllInterfaces.Concat([contract]);
        }
        if (parameter is INamedTypeSymbol named && argument.Parameter.OriginalDefinition.Type is ITypeParameterSymbol original)
        {
            var definitions = original.ConstraintTypes.OfType<INamedTypeSymbol>().Concat(original.AllInterfaces).Select(type => type.OriginalDefinition);
            return named.AllInterfaces.Where(type => definitions.Contains(type.OriginalDefinition, SymbolEqualityComparer.Default));
        }
        return [];
    }

    private void VisitExternalEnumerableContract(INamedTypeSymbol contract, INamedTypeSymbol? source, TypeSubstitutions substitutions)
    {
        var asynchronous = SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, asyncEnumerable);
        var name = asynchronous ? GetAsyncEnumeratorMethod : GetEnumeratorMethod;
        var enumerator = contract.GetMembers(name).OfType<IMethodSymbol>().Single();
        VisitExternalEnumerator(source is null ? enumerator : source.FindImplementationForInterfaceMember(enumerator) as IMethodSymbol, substitutions);
        if (!asynchronous)
        {
            VisitExternalCollection(contract, source, substitutions);
        }
    }

    private void VisitExternalCollection(INamedTypeSymbol enumerableContract, INamedTypeSymbol? source, TypeSubstitutions substitutions)
    {
        foreach (var contract in CollectionContracts(enumerableContract))
        {
            foreach (var member in contract.GetMembers())
            {
                VisitPatternMember(source is null ? member : source.FindImplementationForInterfaceMember(member), substitutions);
            }
        }
    }

    private IEnumerable<INamedTypeSymbol> CollectionContracts(INamedTypeSymbol enumerableContract)
    {
        var entries = enumerableContract.TypeArguments.OfType<INamedTypeSymbol>()
            .Where(element => SymbolEqualityComparer.Default.Equals(element.OriginalDefinition, keyValuePair));
        foreach (var entry in entries)
        {
            foreach (var definition in collectionDefinitions.Where(definition => definition.Arity == DictionaryArity))
            {
                yield return definition.Construct([.. entry.TypeArguments]);
            }
        }
        var collections = collectionDefinitions.Where(definition => definition.Arity <= SequenceArity &&
            (definition.Arity == 0 || enumerableContract.Arity != 0));
        foreach (var definition in collections)
        {
            yield return definition.Arity == 0 ? definition : definition.Construct([.. enumerableContract.TypeArguments]);
        }
    }

    private void VisitExternalEnumerator(IMethodSymbol? getEnumerator, TypeSubstitutions substitutions)
    {
        if (getEnumerator is null)
        {
            return;
        }
        VisitMethod(getEnumerator, substitutions);
        var enumerator = (INamedTypeSymbol)Substitute(getEnumerator.ReturnType, substitutions);
        var members = enumerator.AllInterfaces.Concat([enumerator]).SelectMany(type => type.GetMembers()).ToArray();
        foreach (var method in members.OfType<IMethodSymbol>().Where(method => method.Name is MoveNextMethod or MoveNextAsyncMethod or DisposeMethod or DisposeAsyncMethod))
        {
            VisitMethod(method, substitutions);
        }
        foreach (var property in members.OfType<IPropertySymbol>())
        {
            VisitMethods(substitutions, property.GetMethod);
        }
    }

    private IEnumerable<INamedTypeSymbol> EnumerableContracts(ITypeSymbol? type)
        => type is INamedTypeSymbol named
            ? named.AllInterfaces.Concat([named]).Where(contract =>
                SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, enumerable) ||
                SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, genericEnumerable) ||
                SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, asyncEnumerable))
            : [];
}
