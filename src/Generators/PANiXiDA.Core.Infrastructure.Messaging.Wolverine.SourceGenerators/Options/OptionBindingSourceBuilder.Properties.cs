using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionBindingSourceBuilder
{
    private const string GetterSuffix = "Get";
    private const string SetterSuffix = "Set";
    private const string PropertyValuePrefix = "value";

    private void AppendProperties(StringBuilder body, INamedTypeSymbol type, string method, string[] parameters)
    {
        body.Append($"        var children = new {Collections}Dictionary<string, {Section}>(global::System.StringComparer.OrdinalIgnoreCase);\n")
            .Append("        foreach (var child in section.GetChildren()) children[child.Key] = child;\n");
        var index = 0;
        foreach (var property in GetProperties(type))
        {
            AppendProperty(body, type, property, method, index++, type.IsReferenceType && parameters.Contains(property.Name));
        }

        body.Append(ReturnOption);
    }

    private void AppendProperty(StringBuilder body, INamedTypeSymbol type, IPropertySymbol property, string method, int index, bool constructorBound)
    {
        var writable = property.SetMethod?.DeclaredAccessibility == Accessibility.Public;
        AppendPropertySection(body, property, index);
        if (IsAbstractFrameworkMember(property))
        {
            body.Append($"        if (hasChild{index}) throw new global::System.NotSupportedException($\"The framework property {property.Name} at '{{child{index}.Path}}' requires a concrete configuration model.\");\n");
            return;
        }
        var receiver = property.ContainingType.IsValueType ? "ref " + OptionVariable : OptionVariable;
        var getter = AppendGetter(property, method + GetterSuffix + index) + "(" + receiver + ")";
        var probe = ConversionVariable + index;
        AppendConversionProbe(body, property.Type, probe);
        var initial = InitialValue(property.Type, ChildVariable + index, getter, probe, readOnly: !writable);
        var byteArray = IsByteArray(property.Type);
        var initialArgument = byteArray ? DefaultValue : initial;
        var initialGetter = byteArray ? $", getInitialValue: () => {initial}" : string.Empty;
        var value = PropertyValuePrefix + index;
        body.Append($"        var changed{index} = false;\n")
            .Append($"        {Name(property.Type)} {value} = {(constructorBound ? "!created && " : string.Empty)}hasChild{index}\n")
            .Append($"            ? {Build(property.Type)}(child{index}, {initialArgument}, out changed{index}, {(writable ? GeneratedSource.FalseLiteral : GeneratedSource.TrueLiteral)}{ConversionArgument(property.Type, probe, validateAssignment: writable)}{initialGetter})\n")
            .Append($"            : {(writable ? getter : DefaultValue)};\n");
        if (!writable)
        {
            return;
        }

        if (property.Type.IsReferenceType || IsNullable(property.Type))
        {
            body.Append($"        if ({(constructorBound ? "created || " : string.Empty)}{value} is not null || changed{index})\n");
        }

        body.Append("        {\n");
        AppendSetter(body, type, property, method + SetterSuffix + index, value);
        body.Append("        }\n");
    }

    private bool IsAbstractFrameworkMember(IPropertySymbol property)
    {
        var model = property.Type is IArrayTypeSymbol array ? array.ElementType : property.Type;
        return model is { TypeKind: TypeKind.Class, IsAbstract: true } &&
            SymbolEqualityComparer.Default.Equals(property.ContainingAssembly, compilation.GetSpecialType(SpecialType.System_Object).ContainingAssembly);
    }

    private void AppendSetter(StringBuilder body, INamedTypeSymbol type, IPropertySymbol property, string method, string value)
    {
        if (property.SetMethod!.IsInitOnly)
        {
            var reference = property.ContainingType.IsValueType ? "ref " : string.Empty;
            var setter = AppendAccessor(property.SetMethod, method);
            AppendInvocation(body, $"{setter}({reference}option, {value});", indent: "            ");
        }
        else
        {
            var receiver = Name(property.ContainingType);
            if (!property.IsStatic)
            {
                receiver = SymbolEqualityComparer.Default.Equals(type, property.ContainingType)
                    ? OptionVariable : $"(({Name(property.ContainingType)})option)";
            }
            AppendInvocation(body, $"{receiver}.@{property.Name} = {value};", indent: "            ");
        }
    }

    private void AppendPropertySection(StringBuilder body, IPropertySymbol property, int index)
    {
        var key = property.GetAttributes().FirstOrDefault(attribute =>
            SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, keyNameAttribute))
            ?.ConstructorArguments.FirstOrDefault().Value as string ?? property.Name;
        if (string.IsNullOrWhiteSpace(key))
        {
            key = property.Name;
        }
        var literal = SymbolDisplay.FormatLiteral(key, true);
        var lookup = $"children.TryGetValue({literal}, out _)";
        var separator = key.LastIndexOf(':');
        if (Name(property.Type) == Section)
        {
            lookup = GeneratedSource.TrueLiteral;
        }
        else if (separator >= 0)
        {
            var parent = SymbolDisplay.FormatLiteral(key.Substring(0, separator), true);
            var childKey = SymbolDisplay.FormatLiteral(key.Substring(separator + 1), true);
            lookup = $"global::System.Linq.Enumerable.Any(section.GetSection({parent}).GetChildren(), child => global::System.String.Equals(child.Key, {childKey}, global::System.StringComparison.OrdinalIgnoreCase))";
        }
        body.Append($"        var hasChild{index} = {lookup};\n")
            .Append($"        var child{index} = hasChild{index} ? section.GetSection({literal}) : default;\n");
    }

    private string AppendGetter(IPropertySymbol property, string method)
    {
        var body = new StringBuilder();
        var reference = property.ContainingType.IsValueType ? "ref " : string.Empty;
        AppendInvocation(body, $"return {(property.IsStatic ? Name(property.ContainingType) : OptionVariable)}.@{property.Name};");
        source.Append($"    private static {Name(property.Type)} {method}({reference}{Name(property.ContainingType)} option)\n    {{\n")
            .Append(body).Append(EndMethod);
        return method;
    }

    private string InitialValue(ITypeSymbol type, string child, string getter, string probe = ConversionVariable, bool readOnly = false)
    {
        if (IsByteArray(type))
        {
            return readOnly ? $"!IsNullValue({child}) && {child}.Value is null && global::System.Linq.Enumerable.Any({child}.GetChildren()) ? default : {getter}" : getter;
        }
        if (readOnly && IsArrayLike(type))
        {
            return $"global::System.Linq.Enumerable.Any({child}.GetChildren()) || !global::System.String.IsNullOrEmpty({child}.Value) ? default : {getter}";
        }
        var readOnlyLeaf = $"!global::System.String.IsNullOrEmpty({child}.Value) && !global::System.Linq.Enumerable.Any({child}.GetChildren())";
        var skipGetter = readOnly ? readOnlyLeaf + " || " : string.Empty;
        var conversion = ScalarConversionCondition(type, child, probe);
        if (conversion == GeneratedSource.TrueLiteral)
        {
            return GetConversion(type) is not null
                ? $"{child}.Value is not null || IsNullValue({child}) || !global::System.Linq.Enumerable.Any({child}.GetChildren()) ? default : {getter}"
                : DefaultValue;
        }
        if (conversion != GeneratedSource.FalseLiteral)
        {
            var nullValue = IsNullable(type) ? $"IsNullValue({child}) || " : string.Empty;
            return $"{skipGetter}{nullValue}({child}.Value is not null || IsNullValue({child}) || !global::System.Linq.Enumerable.Any({child}.GetChildren())) && ({conversion}) ? default : {getter}";
        }
        if (IsNullable(type))
        {
            return $"{skipGetter}IsNullValue({child}) || ({child}.Value is null && !global::System.Linq.Enumerable.Any({child}.GetChildren())) ? default : {getter}";
        }
        return readOnly ? $"{readOnlyLeaf} ? default : {getter}" : getter;
    }

    private static bool IsByteArray(ITypeSymbol type)
        => type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Byte };

    private static bool IsArrayLike(ITypeSymbol type)
        => type is IArrayTypeSymbol || type.OriginalDefinition.ToDisplayString() is
            EnumerableInterface or ReadOnlyCollectionInterface or ReadOnlyListInterface;

    private static IEnumerable<IPropertySymbol> GetProperties(INamedTypeSymbol type, bool includeNonBindable = false)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
            {
                if (includeNonBindable || (property.SetMethod?.IsOverride != true && !property.IsIndexer &&
                    property.GetMethod?.DeclaredAccessibility == Accessibility.Public))
                {
                    yield return property;
                }
            }
        }
    }
}
