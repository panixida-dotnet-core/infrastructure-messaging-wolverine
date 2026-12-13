using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using TypeSubstitutions = System.Collections.Generic.Dictionary<Microsoft.CodeAnalysis.ITypeParameterSymbol, Microsoft.CodeAnalysis.ITypeSymbol>;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionTypeDiscovery
{
    private const string RecordCloneMethod = "<Clone>$";

    private const string SubstitutionSeparator = ";";
    private const string MemberSeparator = ".";
    private const string AssignmentSeparator = "=";
    private const string KeySeparator = "|";

    private void VisitGenericField(IFieldSymbol field, TypeSubstitutions substitutions)
    {
        var containing = field.ContainingType!;
        var arguments = ContainingArguments(containing, substitutions);
        VisitDefinition(field.OriginalDefinition, arguments);
        VisitMemberTemplates(field.OriginalDefinition, arguments);
        VisitStaticInitialization(containing, arguments);
    }

    private void VisitMemberTemplates(ISymbol member, TypeSubstitutions substitutions)
    {
        foreach (var template in templates.Read(member))
        {
            AddType(Substitute(template, substitutions));
        }
    }

    private void VisitMethods(TypeSubstitutions substitutions, params IMethodSymbol?[] methods)
    {
        foreach (var method in methods.OfType<IMethodSymbol>())
        {
            VisitMethod(method, substitutions);
        }
    }

    private void VisitMethod(IMethodSymbol method, TypeSubstitutions inherited)
    {
        var containing = method.ContainingType!;
        var substitutions = ContainingArguments(containing, inherited);
        var definition = (method.ReducedFrom ?? method).OriginalDefinition;
        var implementation = definition.PartialImplementationPart ?? definition;
        var methodArguments = method.TypeArguments.Select(argument => Substitute(argument, inherited)).ToArray();
        for (var index = 0; index < method.TypeArguments.Length; index++)
        {
            substitutions[definition.TypeParameters[index]] = methodArguments[index];
            substitutions[implementation.TypeParameters[index]] = methodArguments[index];
        }
        if (!activeMethods.TryEnter(definition, substitutions, out var entered))
        {
            return;
        }

        foreach (var argument in methodArguments)
        {
            AddType(argument);
        }
        AddType(Substitute(method.ReturnType, substitutions));
        VisitAsyncBuilder(method, substitutions);
        VisitDefinition(DispatchDefinition(definition), substitutions);
        if (method.IsGenericMethod || containing.IsGenericType)
        {
            VisitMemberTemplates(definition, substitutions);
        }
        if (method.MethodKind is MethodKind.Ordinary or MethodKind.PropertyGet or MethodKind.PropertySet or MethodKind.EventAdd or MethodKind.EventRemove or
            MethodKind.UserDefinedOperator or MethodKind.Conversion &&
            (containing.TypeKind == TypeKind.Interface || method.IsVirtual || method.IsAbstract || method.IsOverride))
        {
            VisitDispatchCall(method, substitutions);
        }
        if (containing.IsRecord && method is { IsImplicitlyDeclared: true, Name: RecordCloneMethod })
        {
            VisitMethods(substitutions, containing.InstanceConstructors.FirstOrDefault(IsRecordCopyConstructor));
        }
        if (containing.IsGenericType)
        {
            VisitStaticInitialization(containing, substitutions);
            if (method.MethodKind == MethodKind.Constructor)
            {
                VisitDefinition(containing.OriginalDefinition, substitutions, instanceInitializers: true);
            }
        }
        if (method.MethodKind == MethodKind.Constructor)
        {
            AddType(Substitute(containing, substitutions));
            VisitImplicitBaseConstructor(implementation, containing, substitutions);
        }
        activeMethods.Exit(definition, entered);
    }

    private void VisitImplicitBaseConstructor(IMethodSymbol method, INamedTypeSymbol containing,
        TypeSubstitutions substitutions)
    {
        var baseType = containing.BaseType;
        if (baseType is null || !HasSource(containing) ||
            !HasSource(baseType) && !templates.HasExports(baseType.ContainingAssembly!) ||
            method.OriginalDefinition.DeclaringSyntaxReferences.SelectMany(reference => reference.GetSyntax(token).ChildNodes())
                .Any(IsExplicitConstructorInitializer))
        {
            return;
        }

        var copyConstructor = method.IsImplicitlyDeclared && IsRecordCopyConstructor(method);
        var candidates = baseType.InstanceConstructors
            .Where(constructor => (copyConstructor ? IsRecordCopyConstructor(constructor) :
                constructor.Parameters.All(parameter => parameter.IsOptional || parameter.IsParams)) &&
                compilation.IsSymbolAccessibleWithin(constructor, containing))
            .OrderBy(constructor => constructor.Parameters.Any(parameter => parameter.IsParams))
            .ThenBy(constructor => constructor.Parameters.Length);
        foreach (var constructor in candidates.Take(1))
        {
            VisitMethod(constructor, substitutions);
        }
    }

    private static bool IsRecordCopyConstructor(IMethodSymbol method)
        => method.ContainingType is { IsRecord: true, IsValueType: false } containing &&
            method.MethodKind == MethodKind.Constructor && method.Parameters.Length == 1 &&
            SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, containing);

    private static bool IsExplicitConstructorInitializer(SyntaxNode node)
        => node is ConstructorInitializerSyntax ||
           node is BaseListSyntax baseList && baseList.Types.OfType<PrimaryConstructorBaseTypeSyntax>().Any();

    private bool HasSource(ISymbol definition)
        => definition.DeclaringSyntaxReferences.Any(reference => compilation.ContainsSyntaxTree(reference.SyntaxTree));

    private void VisitStaticInitialization(INamedTypeSymbol type, TypeSubstitutions substitutions)
    {
        foreach (var initializer in type.OriginalDefinition.StaticConstructors)
        {
            VisitDefinition(initializer, substitutions);
        }
        VisitDefinition(type.OriginalDefinition, substitutions);
    }

    private TypeSubstitutions ContainingArguments(INamedTypeSymbol? type,
        TypeSubstitutions inherited)
    {
        var substitutions = new TypeSubstitutions(inherited, SymbolEqualityComparer.Default);
        for (var containing = type; containing is not null; containing = containing.ContainingType)
        {
            for (var index = 0; index < containing.TypeArguments.Length; index++)
            {
                substitutions[containing.OriginalDefinition.TypeParameters[index]] = Substitute(containing.TypeArguments[index], inherited);
            }
        }
        return substitutions;
    }

    private void VisitDefinition(ISymbol definition, TypeSubstitutions substitutions, bool instanceInitializers = false)
    {
        if (!HasSource(definition))
        {
            return;
        }
        if (!collectTemplates && substitutions.Values.Any(IsOpenArgument))
        {
            return;
        }
        var activeDefinitions = instanceInitializers ? activeInstanceInitializers : active;
        if (!activeDefinitions.TryEnter(definition, substitutions, out var entered))
        {
            return;
        }

        var key = definition.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) + KeySeparator + instanceInitializers + KeySeparator + string.Join(SubstitutionSeparator, substitutions
            .Select(pair => pair.Key.ContainingSymbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) + MemberSeparator + pair.Key.Name + AssignmentSeparator + pair.Value.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
            .OrderBy(value => value, StringComparer.Ordinal));
        if (!visited.Add(key))
        {
            activeDefinitions.Exit(definition, entered);
            return;
        }

        if (definition is INamedTypeSymbol typeDefinition)
        {
            VisitMemberInitializers(typeDefinition, substitutions, instanceInitializers);
        }
        else
        {
            foreach (var reference in definition.DeclaringSyntaxReferences)
            {
                Visit(reference.GetSyntax(token), substitutions);
            }
        }
        activeDefinitions.Exit(definition, entered);
    }

    private void VisitMemberInitializers(INamedTypeSymbol type, TypeSubstitutions substitutions, bool instanceInitializers)
    {
        var initializers = type.GetMembers()
            .Where(member => member is IFieldSymbol or IPropertySymbol or IEventSymbol && member.IsStatic != instanceInitializers)
            .SelectMany(member => member.DeclaringSyntaxReferences)
            .SelectMany(reference => reference.GetSyntax(token).ChildNodes().OfType<EqualsValueClauseSyntax>());
        foreach (var initializer in initializers)
        {
            Visit(initializer, substitutions);
        }
    }
}
