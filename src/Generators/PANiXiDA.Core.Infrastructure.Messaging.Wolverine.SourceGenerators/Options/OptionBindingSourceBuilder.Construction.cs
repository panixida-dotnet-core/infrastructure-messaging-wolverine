using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionBindingSourceBuilder
{
    private const string AmbiguousConstructor = "it has multiple public parameterized constructors.";
    private const string MissingConstructor = "it is missing a public instance constructor.";
    private const string ConstructorSuffix = "Construct";
    private const string InvalidConstructorSuffix = "CannotCreate";
    private const string TypeParameterPrefix = "T";
    private const string ConstructorAccessor = "Constructor";
    private const string MethodAccessor = "Method, Name = ";
    private const string AccessorMethod = "Invoke";
    private const string AccessorSuffix = "." + AccessorMethod;
    private const string FactorySuffix = "Create";
    private const string ParameterSuffix = "Parameter";
    private const string ArgumentPrefix = "argument";
    private const string SectionVariable = "section";

    private const string ParameterCast = "({0}){1}{2}";
    private const string ArgumentDeclaration = "{0} " + ArgumentPrefix + "{1}";
    private const string ReceiverDeclaration = "{0}{1} " + OptionVariable;
    private const string MissingPropertySeparator = ",";
    private const string InvalidParameters = "one or more parameters cannot be bound to. Constructor parameters cannot be declared as in, out, or ref. Invalid parameters are: '{0}'";
    private const string MissingProperties = "one or more parameters cannot be bound to. Constructor parameters must have corresponding properties. Fields are not supported. Missing properties are: '{0}'";
    private const string GetParameterSection = "section.GetSection";
    private const string InvokeConstructor = "return {0}({1});";

    private const string ConstructorSignature = $$$"""
            private static {0} {1}{{{ConstructorSuffix}}}({2})
            {{

        """;

    private const string ReturnKeyword = "return ";
    private const string CheckParameterSection = "        if (!global::Microsoft.Extensions.Configuration.ConfigurationExtensions.Exists(section)) {0};\n";
    private const string NonEmptySection = " && section.Value != string.Empty";
    private const string LeafSection = " && !" + AnyChildren;

    private const string RejectUnconvertibleParameter = """
                if (section.Value is not null{0}{1} && !({2}))
                    throw new global::System.ArgumentException($"Object of type 'System.String' cannot be converted to type '{{typeof({3})}}'.");

        """;

    private const string BindParameter = """
                var value = {0}(section, default, out _, out var convertedNull, hasExistingValue: false{1});
                if (convertedNull) {2};

        """;

    private const string MergeParameterSeed = $$$"""
                if (section.Value is {{ Length: > 0 }} seed && {{{AnyChildren}}})
                    return MergeConstructorSeed<{0}>(seed, value);

        """;

    private const string ReturnOptionalValue = "        return value is null ? {0} : value;\n";
    private const string ReturnValue = "        return value;\n";

    private const string ParameterSignature = $$$"""
            private static {0} {1}({{{Section}}} section)
            {{

        """;

    private const string InvocationException = "new global::System.Reflection.TargetInvocationException(exception)";
    private const string ActivationException = "new global::System.InvalidOperationException($\"Failed to create instance of type '{{typeof({0})}}'.\", {1})";

    private const string GuardedInvocation = """
        {0}try
        {0}{{
        {0}    {1}
        {0}}}
        {0}catch (global::System.Exception exception)
        {0}{{
        {0}    throw {2};
        {0}}}

        """;

    private const string MissingParameterException = "throw new global::System.InvalidOperationException($\"Cannot create instance of type '{{typeof({0})}}' because parameter '{1}' has no matching config. Each parameter in the constructor that does not have a default value must have a corresponding config entry.\")";
    private const string DecimalSuffix = "m";
    private const string ThrowInvalidConstruction = "    private static {0} {1}() => throw new global::System.InvalidOperationException($\"Cannot create instance of type '{{typeof({0})}}' because \" + {2});\n";
    private const string AccessorDeclaration = "    private static class {0}{1}\n";
    private const string AccessorConstraint = "        where {0} : {1}\n";
    private const string BeginAccessor = "    {\n";
    private const string EscapedParameterPrefix = " @";
    private const string VoidType = "void";

    private const string AccessorSignature = $$$"""
                [{{{Accessor}}}({{{AccessorKind}}}{0})]
                internal static extern {1} {{{AccessorMethod}}}({2});
            }}

        """;

    private const string UnmanagedConstraint = "unmanaged";
    private const string StructConstraint = "struct";
    private const string ClassConstraint = "class";
    private const string NotNullConstraint = "notnull";
    private const string ConstructorConstraint = "new()";

    private string Construction(INamedTypeSymbol type, string method)
    {
        var constructor = GetConstructor(type);
        if (constructor is null)
        {
            var reason = type.InstanceConstructors.Any(candidate => candidate.DeclaredAccessibility == Accessibility.Public)
                ? AmbiguousConstructor : MissingConstructor;
            return InvalidConstruction(type, method, reason);
        }

        if (type.IsValueType && constructor.IsImplicitlyDeclared)
        {
            return GeneratedSource.Invoke(DefaultValue, Name(type));
        }

        var properties = GetProperties(type, includeNonBindable: true).ToArray();
        var invalid = constructor.Parameters.FirstOrDefault(parameter => parameter.RefKind != RefKind.None);
        if (invalid is not null)
        {
            return InvalidConstruction(type, method, string.Format(InvalidParameters, invalid.Name));
        }
        var missing = constructor.Parameters.Where(parameter => !properties.Any(property => string.Equals(property.Name, parameter.Name, StringComparison.OrdinalIgnoreCase)))
            .Select(parameter => parameter.Name).ToArray();
        if (missing.Length > 0)
        {
            return InvalidConstruction(type, method, string.Format(MissingProperties, string.Join(MissingPropertySeparator, missing)));
        }
        var arguments = new List<string>();
        var signature = new List<string>();
        foreach (var parameter in constructor.Parameters)
        {
            var section = GeneratedSource.Invoke(GetParameterSection, SymbolDisplay.FormatLiteral(parameter.Name, true));
            var parameterMethod = AppendParameter(type, parameter, method + ParameterSuffix + arguments.Count);
            arguments.Add(GeneratedSource.Invoke(parameterMethod, section));
            signature.Add(string.Format(ArgumentDeclaration, Name(parameter.Type), signature.Count));
        }

        var invocation = properties.Any(property => property.IsRequired)
            ? AppendAccessor(constructor, method + FactorySuffix)
            : NewExpression + Name(type);
        var body = new StringBuilder();
        var parameterNames = Enumerable.Range(0, arguments.Count).Select(index => ArgumentPrefix + index);
        AppendInvocation(body, string.Format(InvokeConstructor, invocation, string.Join(GeneratedSource.ArgumentSeparator, parameterNames)),
            activationType: arguments.Count == 0 ? Name(type) : null);
        source.AppendFormat(ConstructorSignature, Name(type), method, string.Join(GeneratedSource.ArgumentSeparator, signature))
            .Append(body).Append(GeneratedSource.EndMethod);

        return GeneratedSource.Invoke(method + ConstructorSuffix, string.Join(GeneratedSource.ArgumentSeparator, arguments));
    }

    private string AppendParameter(INamedTypeSymbol type, IParameterSymbol parameter, string method)
    {
        var parameterType = parameter.Type;
        var missing = MissingParameter(type, parameter);
        var missingStatement = parameter.HasExplicitDefaultValue ? ReturnKeyword + missing : missing;
        var body = new StringBuilder();
        if (Name(parameterType) != Section)
        {
            body.AppendFormat(CheckParameterSection, missingStatement);
        }
        AppendConversionProbe(body, parameterType);
        var conversion = ScalarConversionCondition(parameterType, SectionVariable);
        var arraySeed = false;
        if (conversion != GeneratedSource.TrueLiteral)
        {
            var nullableEmpty = IsNullable(parameterType) ? NonEmptySection : string.Empty;
            arraySeed = IsArrayLike(parameterType);
            var arrayLeaf = arraySeed ? LeafSection : string.Empty;
            body.AppendFormat(RejectUnconvertibleParameter, nullableEmpty, arrayLeaf, conversion, Name(parameterType));
        }

        body.AppendFormat(BindParameter, Build(parameterType), ConversionArgument(parameterType, validateAssignment: true), missingStatement);
        if (arraySeed)
        {
            var element = parameterType is IArrayTypeSymbol array ? array.ElementType : ((INamedTypeSymbol)parameterType).TypeArguments[0];
            body.AppendFormat(MergeParameterSeed, Name(element));
        }
        body.Append(parameterType.IsReferenceType || IsNullable(parameterType)
            ? string.Format(ReturnOptionalValue, missing)
            : ReturnValue);
        source.AppendFormat(ParameterSignature, Name(parameterType), method)
            .Append(body).Append(GeneratedSource.EndMethod);
        return method;
    }

    private static void AppendInvocation(StringBuilder body, string statement, string? activationType = null, string indent = GeneratedSource.StatementIndent)
    {
        var exception = InvocationException;
        if (activationType is not null)
        {
            exception = string.Format(ActivationException, activationType, exception);
        }

        body.AppendFormat(GuardedInvocation, indent, statement, exception);
    }

    private static string MissingParameter(INamedTypeSymbol type, IParameterSymbol parameter)
    {
        if (!parameter.HasExplicitDefaultValue)
        {
            return string.Format(MissingParameterException, Name(type), parameter.Name);
        }

        if (parameter.ExplicitDefaultValue is null)
        {
            return DefaultValue;
        }

        var suffix = parameter.ExplicitDefaultValue is decimal ? DecimalSuffix : string.Empty;
        var literal = SymbolDisplay.FormatPrimitive(parameter.ExplicitDefaultValue, quoteStrings: true, useHexadecimalNumbers: false);
        return string.Format(ParameterCast, Name(parameter.Type), literal, suffix);
    }

    private string InvalidConstruction(INamedTypeSymbol type, string method, string message)
    {
        var factory = method + InvalidConstructorSuffix;
        source.AppendFormat(ThrowInvalidConstruction, Name(type), factory, SymbolDisplay.FormatLiteral(message, true));
        return factory + EmptyArguments;
    }

    private string AppendAccessor(IMethodSymbol target, string accessorName)
    {
        var containingTypes = new Stack<INamedTypeSymbol>();
        for (var type = target.ContainingType; type is not null; type = type.ContainingType)
        {
            containingTypes.Push(type);
        }

        var parameters = containingTypes.SelectMany(type => type.OriginalDefinition.TypeParameters).ToArray();
        var arguments = containingTypes.SelectMany(type => type.TypeArguments).ToArray();
        var parameterNames = parameters.Select((_, index) => TypeParameterPrefix + index).ToArray();
        string DefinitionName(ISymbol symbol) => string.Concat(symbol.ToDisplayParts(SymbolDisplayFormat.FullyQualifiedFormat)
            .Select(part => part.Symbol is ITypeParameterSymbol parameter
                ? parameterNames[Array.FindIndex(parameters, candidate => SymbolEqualityComparer.Default.Equals(candidate, parameter))]
                : part.ToString()));
        var definition = target.OriginalDefinition;
        var generic = parameters.Length == 0 ? string.Empty : GeneratedSource.TypeArguments(string.Join(GeneratedSource.ArgumentSeparator, parameterNames));
        source.AppendFormat(AccessorDeclaration, accessorName, generic);
        for (var index = 0; index < parameters.Length; index++)
        {
            var constraints = GetConstraints(parameters[index], DefinitionName);
            if (constraints.Count > 0)
            {
                source.AppendFormat(AccessorConstraint, parameterNames[index], string.Join(GeneratedSource.ArgumentSeparator, constraints));
            }
        }

        source.Append(BeginAccessor);
        var constructor = target.MethodKind == MethodKind.Constructor;
        var kind = constructor ? ConstructorAccessor : MethodAccessor + SymbolDisplay.FormatLiteral(target.MetadataName, true);
        var signature = definition.Parameters.Select(parameter => DefinitionName(parameter.Type) + EscapedParameterPrefix + parameter.Name).ToList();
        if (!constructor)
        {
            var modifier = target.ContainingType.IsValueType ? ReferenceModifier : string.Empty;
            signature.Insert(0, string.Format(ReceiverDeclaration, modifier, DefinitionName(definition.ContainingType)));
        }

        var returnType = constructor ? DefinitionName(definition.ContainingType) : VoidType;
        source.AppendFormat(AccessorSignature, kind, returnType, string.Join(GeneratedSource.ArgumentSeparator, signature));
        var typeArguments = arguments.Length == 0 ? string.Empty
            : GeneratedSource.TypeArguments(string.Join(GeneratedSource.ArgumentSeparator, arguments.Select(Name)));
        return accessorName + typeArguments + AccessorSuffix;
    }

    private static List<string> GetConstraints(ITypeParameterSymbol parameter, Func<ISymbol, string> name)
    {
        var constraints = new List<string>();
        if (parameter.HasUnmanagedTypeConstraint)
        {
            constraints.Add(UnmanagedConstraint);
        }
        else if (parameter.HasValueTypeConstraint)
        {
            constraints.Add(StructConstraint);
        }
        else if (parameter.HasReferenceTypeConstraint)
        {
            constraints.Add(ClassConstraint);
        }
        else if (parameter.HasNotNullConstraint)
        {
            constraints.Add(NotNullConstraint);
        }

        constraints.AddRange(parameter.ConstraintTypes.Select(type => name(type)));
        if (parameter.HasConstructorConstraint)
        {
            constraints.Add(ConstructorConstraint);
        }
        return constraints;
    }

    private static IMethodSymbol? GetConstructor(INamedTypeSymbol type)
    {
        var constructors = type.InstanceConstructors.Where(constructor => constructor.DeclaredAccessibility == Accessibility.Public).ToArray();
        return constructors.FirstOrDefault(candidate => candidate.Parameters.Length == 0) ??
            (constructors.Length == 1 ? constructors[0] : null);
    }
}
