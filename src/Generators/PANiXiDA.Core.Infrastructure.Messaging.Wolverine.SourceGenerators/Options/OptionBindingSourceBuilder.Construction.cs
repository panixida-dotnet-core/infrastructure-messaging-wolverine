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
    private const string FactorySuffix = "Create";
    private const string ParameterSuffix = "Parameter";
    private const string ArgumentPrefix = "argument";
    private const string SectionVariable = "section";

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
            return "default(" + Name(type) + ")";
        }

        var properties = GetProperties(type, includeNonBindable: true).ToArray();
        var invalid = constructor.Parameters.FirstOrDefault(parameter => parameter.RefKind != RefKind.None);
        if (invalid is not null)
        {
            return InvalidConstruction(type, method, $"one or more parameters cannot be bound to. Constructor parameters cannot be declared as in, out, or ref. Invalid parameters are: '{invalid.Name}'");
        }
        var missing = constructor.Parameters.Where(parameter => !properties.Any(property => string.Equals(property.Name, parameter.Name, StringComparison.OrdinalIgnoreCase)))
            .Select(parameter => parameter.Name).ToArray();
        if (missing.Length > 0)
        {
            return InvalidConstruction(type, method, $"one or more parameters cannot be bound to. Constructor parameters must have corresponding properties. Fields are not supported. Missing properties are: '{string.Join(",", missing)}'");
        }
        var arguments = new List<string>();
        var signature = new List<string>();
        foreach (var parameter in constructor.Parameters)
        {
            var section = "section.GetSection(" + SymbolDisplay.FormatLiteral(parameter.Name, true) + ")";
            arguments.Add(AppendParameter(type, parameter, method + ParameterSuffix + arguments.Count) + "(" + section + ")");
            signature.Add(Name(parameter.Type) + " " + ArgumentPrefix + signature.Count);
        }

        var invocation = properties.Any(property => property.IsRequired)
            ? AppendAccessor(constructor, method + FactorySuffix)
            : "new " + Name(type);
        var body = new StringBuilder();
        var parameterNames = Enumerable.Range(0, arguments.Count).Select(index => ArgumentPrefix + index);
        AppendInvocation(body, $"return {invocation}({string.Join(", ", parameterNames)});",
            activationType: arguments.Count == 0 ? Name(type) : null);
        source.Append($"    private static {Name(type)} {method}{ConstructorSuffix}({string.Join(", ", signature)})\n    {{\n")
            .Append(body).Append(EndMethod);

        return method + ConstructorSuffix + "(" + string.Join(", ", arguments) + ")";
    }

    private string AppendParameter(INamedTypeSymbol type, IParameterSymbol parameter, string method)
    {
        var parameterType = parameter.Type;
        var missing = MissingParameter(type, parameter);
        var missingStatement = parameter.HasExplicitDefaultValue ? "return " + missing : missing;
        var body = new StringBuilder();
        if (Name(parameterType) != Section)
        {
            body.Append($"        if (!global::Microsoft.Extensions.Configuration.ConfigurationExtensions.Exists(section)) {missingStatement};\n");
        }
        AppendConversionProbe(body, parameterType);
        var conversion = ScalarConversionCondition(parameterType, SectionVariable);
        var arraySeed = false;
        if (conversion != GeneratedSource.TrueLiteral)
        {
            var nullableEmpty = IsNullable(parameterType) ? " && section.Value != string.Empty" : string.Empty;
            arraySeed = IsArrayLike(parameterType);
            var arrayLeaf = arraySeed ? $" && !{AnyChildren}" : string.Empty;
            body.Append($"        if (section.Value is not null{nullableEmpty}{arrayLeaf} && !({conversion}))\n")
                .Append($"            throw new global::System.ArgumentException($\"Object of type 'System.String' cannot be converted to type '{{typeof({Name(parameterType)})}}'.\");\n");
        }

        body.Append($"        var value = {Build(parameterType)}(section, default, out _, out var convertedNull, hasExistingValue: false{ConversionArgument(parameterType, validateAssignment: true)});\n")
            .Append($"        if (convertedNull) {missingStatement};\n");
        if (arraySeed)
        {
            var element = parameterType is IArrayTypeSymbol array ? array.ElementType : ((INamedTypeSymbol)parameterType).TypeArguments[0];
            body.Append($"        if (section.Value is {{ Length: > 0 }} seed && {AnyChildren})\n")
                .Append($"            return MergeConstructorSeed<{Name(element)}>(seed, value);\n");
        }
        body.Append(parameterType.IsReferenceType || IsNullable(parameterType)
            ? $"        return value is null ? {missing} : value;\n"
            : "        return value;\n");
        source.Append($"    private static {Name(parameterType)} {method}({Section} section)\n    {{\n")
            .Append(body).Append(EndMethod);
        return method;
    }

    private static void AppendInvocation(StringBuilder body, string statement, string? activationType = null, string indent = "        ")
    {
        var exception = "new global::System.Reflection.TargetInvocationException(exception)";
        if (activationType is not null)
        {
            exception = $"new global::System.InvalidOperationException($\"Failed to create instance of type '{{typeof({activationType})}}'.\", {exception})";
        }

        body.Append($"{indent}try\n{indent}{{\n{indent}    {statement}\n{indent}}}\n")
            .Append($"{indent}catch (global::System.Exception exception)\n{indent}{{\n{indent}    throw {exception};\n{indent}}}\n");
    }

    private static string MissingParameter(INamedTypeSymbol type, IParameterSymbol parameter)
    {
        if (!parameter.HasExplicitDefaultValue)
        {
            return $"throw new global::System.InvalidOperationException($\"Cannot create instance of type '{{typeof({Name(type)})}}' because parameter '{parameter.Name}' has no matching config. Each parameter in the constructor that does not have a default value must have a corresponding config entry.\")";
        }

        if (parameter.ExplicitDefaultValue is null)
        {
            return DefaultValue;
        }

        var suffix = parameter.ExplicitDefaultValue is decimal ? "m" : string.Empty;
        return "(" + Name(parameter.Type) + ")" + SymbolDisplay.FormatPrimitive(parameter.ExplicitDefaultValue, quoteStrings: true, useHexadecimalNumbers: false) + suffix;
    }

    private string InvalidConstruction(INamedTypeSymbol type, string method, string message)
    {
        var factory = method + InvalidConstructorSuffix;
        source.Append($"    private static {Name(type)} {factory}() => throw new global::System.InvalidOperationException($\"Cannot create instance of type '{{typeof({Name(type)})}}' because \" + {SymbolDisplay.FormatLiteral(message, true)});\n");
        return factory + "()";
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
        var generic = parameters.Length == 0 ? string.Empty : "<" + string.Join(", ", parameterNames) + ">";
        source.Append($"    private static class {accessorName}{generic}\n");
        for (var index = 0; index < parameters.Length; index++)
        {
            var constraints = GetConstraints(parameters[index], DefinitionName);
            if (constraints.Count > 0)
            {
                source.Append($"        where {parameterNames[index]} : {string.Join(", ", constraints)}\n");
            }
        }

        source.Append("    {\n");
        var constructor = target.MethodKind == MethodKind.Constructor;
        var kind = constructor ? ConstructorAccessor : MethodAccessor + SymbolDisplay.FormatLiteral(target.MetadataName, true);
        var signature = definition.Parameters.Select(parameter => DefinitionName(parameter.Type) + " @" + parameter.Name).ToList();
        if (!constructor)
        {
            signature.Insert(0, (target.ContainingType.IsValueType ? "ref " : string.Empty) + DefinitionName(definition.ContainingType) + " option");
        }

        source.Append($"        [{Accessor}({AccessorKind}{kind})]\n")
            .Append($"        internal static extern {(constructor ? DefinitionName(definition.ContainingType) : "void")} {AccessorMethod}({string.Join(", ", signature)});\n    }}\n");
        return accessorName + (arguments.Length == 0 ? string.Empty : "<" + string.Join(", ", arguments.Select(Name)) + ">") + "." + AccessorMethod;
    }

    private static List<string> GetConstraints(ITypeParameterSymbol parameter, Func<ISymbol, string> name)
    {
        var constraints = new List<string>();
        if (parameter.HasUnmanagedTypeConstraint)
        {
            constraints.Add("unmanaged");
        }
        else if (parameter.HasValueTypeConstraint)
        {
            constraints.Add("struct");
        }
        else if (parameter.HasReferenceTypeConstraint)
        {
            constraints.Add("class");
        }
        else if (parameter.HasNotNullConstraint)
        {
            constraints.Add("notnull");
        }

        constraints.AddRange(parameter.ConstraintTypes.Select(type => name(type)));
        if (parameter.HasConstructorConstraint)
        {
            constraints.Add("new()");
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
