using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Behaviors;

public sealed partial class RequestBehaviorMetadataGenerator
{
    private static INamedTypeSymbol? Close(
        CSharpCompilation compilation,
        INamedTypeSymbol behavior,
        INamedTypeSymbol[] arguments)
    {
        if (!behavior.IsGenericType)
        {
            return behavior;
        }

        if (!HasTypeParameter(behavior) && !behavior.IsUnboundGenericType)
        {
            return behavior;
        }

        var definition = behavior.OriginalDefinition;
        if (definition.Arity != arguments.Length)
        {
            return null;
        }

        for (var i = 0; i < arguments.Length; i++)
        {
            if (!SatisfiesConstraints(compilation, definition, arguments, i))
            {
                return null;
            }
        }

        return definition.Construct(arguments);
    }

    private static bool SatisfiesConstraints(
        CSharpCompilation compilation,
        INamedTypeSymbol definition,
        INamedTypeSymbol[] arguments,
        int index)
    {
        var parameter = definition.TypeParameters[index];
        var argument = arguments[index];
        if ((parameter.HasReferenceTypeConstraint && !argument.IsReferenceType) ||
            (parameter.HasValueTypeConstraint && !argument.IsValueType) ||
            (parameter.HasUnmanagedTypeConstraint && !argument.IsUnmanagedType) ||
            (parameter.HasConstructorConstraint && !argument.IsValueType &&
                (argument.IsAbstract ||
                    !argument.InstanceConstructors.Any(constructor =>
                        constructor.Parameters.Length == 0 &&
                        constructor.DeclaredAccessibility == Accessibility.Public))))
        {
            return false;
        }

        return parameter.ConstraintTypes.All(constraint =>
            IsAssignable(compilation, argument, Substitute(compilation, constraint, definition, arguments)));
    }

    private static ITypeSymbol Substitute(
        Compilation compilation,
        ITypeSymbol type,
        INamedTypeSymbol definition,
        ITypeSymbol[] arguments)
    {
        if (type is ITypeParameterSymbol parameter &&
            SymbolEqualityComparer.Default.Equals(parameter.ContainingSymbol, definition))
        {
            return arguments[parameter.Ordinal];
        }

        if (type is IArrayTypeSymbol array)
        {
            return compilation.CreateArrayTypeSymbol(
                Substitute(compilation, array.ElementType, definition, arguments),
                array.Rank,
                array.NullableAnnotation);
        }

        if (type is not INamedTypeSymbol { IsGenericType: true } named)
        {
            return type;
        }

        var constructedFrom = named.ConstructedFrom;
        if (named.ContainingType is { IsGenericType: true } containingType)
        {
            var substitutedContainer = (INamedTypeSymbol)Substitute(
                compilation,
                containingType,
                definition,
                arguments);
            constructedFrom = substitutedContainer.GetTypeMembers(named.Name, named.Arity).Single();
        }

        return (named.Arity == 0
            ? constructedFrom
            : constructedFrom.Construct(
                [.. named.TypeArguments.Select(argument => Substitute(compilation, argument, definition, arguments))]))
            .WithNullableAnnotation(named.NullableAnnotation);
    }
}
