using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionBindingSourceBuilder
{
    private const char ConfigurationPathSeparator = ':';
    private const string GetterSuffix = "Get";
    private const string SetterSuffix = "Set";
    private const string PropertyValuePrefix = "value";

    private const string IndexChildSections = $$"""
                var children = new {{Collections}}Dictionary<string, {{Section}}>(global::System.StringComparer.OrdinalIgnoreCase);
                foreach (var child in section.GetChildren()) children[child.Key] = child;

        """;

    private const string RejectAbstractMember = "        if (hasChild{0}) throw new global::System.NotSupportedException($\"The framework property {1} at '{{child{0}.Path}}' requires a concrete configuration model.\");\n";
    private const string InitialValueArgument = ", getInitialValue: () => {0}";
    private const string ExistingInstanceCondition = "!created && ";
    private const string CreatedInstanceCondition = "created || ";

    private const string PropertyDeclaration = """
                var changed{0} = false;
                {1} {2} = {3}hasChild{0}

        """;

    private const string BindProperty = "            ? {0}(child{1}, {2}, out changed{1}, {3}{4}{5})\n";
    private const string DefaultPropertyValue = "            : {0};\n";
    private const string CheckPropertyAssignment = "        if ({0}{1} is not null || changed{2})\n";
    private const string BeginAssignment = "        {\n";
    private const string InvokeSetter = "{0}({1}option, {2});";
    private const string SetterIndent = "            ";
    private const string PropertyReceiver = "(({0})option)";
    private const string AssignProperty = "{0}.@{1} = {2};";
    private const string ChildLookup = "children.TryGetValue({0}, out _)";
    private const string NestedChildLookup = "global::System.Linq.Enumerable.Any(section.GetSection({0}).GetChildren(), child => global::System.String.Equals(child.Key, {1}, global::System.StringComparison.OrdinalIgnoreCase))";

    private const string ResolvePropertySection = """
                var hasChild{0} = {1};
                var child{0} = hasChild{0} ? section.GetSection({2}) : default;

        """;

    private const string ReadProperty = "return {0}.@{1};";

    private const string GetterSignature = """
            private static {0} {1}({2}{3} option)
            {{

        """;

    private const string ReadOnlyArrayInitialValue = "!IsNullValue({0}) && {0}.Value is null && global::System.Linq.Enumerable.Any({0}.GetChildren()) ? default : {1}";
    private const string ArrayInitialValue = "global::System.Linq.Enumerable.Any({0}.GetChildren()) || !global::System.String.IsNullOrEmpty({0}.Value) ? default : {1}";
    private const string ReadOnlyLeaf = "!global::System.String.IsNullOrEmpty({0}.Value) && !global::System.Linq.Enumerable.Any({0}.GetChildren())";
    private const string OrOperator = " || ";
    private const string NullableInitialValue = "{0}.Value is not null || IsNullValue({0}) || !global::System.Linq.Enumerable.Any({0}.GetChildren()) ? default : {1}";
    private const string SkipNullValue = "IsNullValue({0}) || ";
    private const string ConvertedInitialValue = "{0}{1}({2}.Value is not null || IsNullValue({2}) || !global::System.Linq.Enumerable.Any({2}.GetChildren())) && ({3}) ? default : {4}";
    private const string ComplexInitialValue = "{0}IsNullValue({1}) || ({1}.Value is null && !global::System.Linq.Enumerable.Any({1}.GetChildren())) ? default : {2}";
    private const string ReadOnlyInitialValue = "{0} ? default : {1}";

    private void AppendProperties(StringBuilder body, INamedTypeSymbol type, string method, string[] parameters)
    {
        body.Append(IndexChildSections);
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
            body.AppendFormat(RejectAbstractMember, index, property.Name);
            return;
        }
        var receiver = property.ContainingType.IsValueType ? ReferenceModifier + OptionVariable : OptionVariable;
        var getter = GeneratedSource.Invoke(AppendGetter(property, method + GetterSuffix + index), receiver);
        var probe = ConversionVariable + index;
        AppendConversionProbe(body, property.Type, probe);
        var initial = InitialValue(property.Type, ChildVariable + index, getter, probe, readOnly: !writable);
        var byteArray = IsByteArray(property.Type);
        var initialArgument = byteArray ? DefaultValue : initial;
        var initialGetter = byteArray ? string.Format(InitialValueArgument, initial) : string.Empty;
        var value = PropertyValuePrefix + index;
        body.AppendFormat(PropertyDeclaration, index, Name(property.Type), value, constructorBound ? ExistingInstanceCondition : string.Empty)
            .AppendFormat(BindProperty, Build(property.Type), index, initialArgument,
                writable ? GeneratedSource.FalseLiteral : GeneratedSource.TrueLiteral,
                ConversionArgument(property.Type, probe, validateAssignment: writable), initialGetter)
            .AppendFormat(DefaultPropertyValue, writable ? getter : DefaultValue);
        if (!writable)
        {
            return;
        }

        if (property.Type.IsReferenceType || IsNullable(property.Type))
        {
            body.AppendFormat(CheckPropertyAssignment, constructorBound ? CreatedInstanceCondition : string.Empty, value, index);
        }

        body.Append(BeginAssignment);
        AppendSetter(body, type, property, method + SetterSuffix + index, value);
        body.Append(EndBlock);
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
            var reference = property.ContainingType.IsValueType ? ReferenceModifier : string.Empty;
            var setter = AppendAccessor(property.SetMethod, method);
            AppendInvocation(body, string.Format(InvokeSetter, setter, reference, value), indent: SetterIndent);
        }
        else
        {
            var receiver = Name(property.ContainingType);
            if (!property.IsStatic)
            {
                receiver = SymbolEqualityComparer.Default.Equals(type, property.ContainingType)
                    ? OptionVariable : string.Format(PropertyReceiver, Name(property.ContainingType));
            }
            AppendInvocation(body, string.Format(AssignProperty, receiver, property.Name, value), indent: SetterIndent);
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
        var lookup = string.Format(ChildLookup, literal);
        var separator = key.LastIndexOf(ConfigurationPathSeparator);
        if (Name(property.Type) == Section)
        {
            lookup = GeneratedSource.TrueLiteral;
        }
        else if (separator >= 0)
        {
            var parent = SymbolDisplay.FormatLiteral(key.Substring(0, separator), true);
            var childKey = SymbolDisplay.FormatLiteral(key.Substring(separator + 1), true);
            lookup = string.Format(NestedChildLookup, parent, childKey);
        }
        body.AppendFormat(ResolvePropertySection, index, lookup, literal);
    }

    private string AppendGetter(IPropertySymbol property, string method)
    {
        var body = new StringBuilder();
        var reference = property.ContainingType.IsValueType ? ReferenceModifier : string.Empty;
        AppendInvocation(body, string.Format(ReadProperty, property.IsStatic ? Name(property.ContainingType) : OptionVariable, property.Name));
        source.AppendFormat(GetterSignature, Name(property.Type), method, reference, Name(property.ContainingType))
            .Append(body).Append(GeneratedSource.EndMethod);
        return method;
    }

    private string InitialValue(ITypeSymbol type, string child, string getter, string probe = ConversionVariable, bool readOnly = false)
    {
        if (IsByteArray(type))
        {
            return readOnly ? string.Format(ReadOnlyArrayInitialValue, child, getter) : getter;
        }
        if (readOnly && IsArrayLike(type))
        {
            return string.Format(ArrayInitialValue, child, getter);
        }
        var readOnlyLeaf = string.Format(ReadOnlyLeaf, child);
        var skipGetter = readOnly ? readOnlyLeaf + OrOperator : string.Empty;
        var conversion = ScalarConversionCondition(type, child, probe);
        if (conversion == GeneratedSource.TrueLiteral)
        {
            return GetConversion(type) is not null
                ? string.Format(NullableInitialValue, child, getter)
                : DefaultValue;
        }
        if (conversion != GeneratedSource.FalseLiteral)
        {
            var nullValue = IsNullable(type) ? string.Format(SkipNullValue, child) : string.Empty;
            return string.Format(ConvertedInitialValue, skipGetter, nullValue, child, conversion, getter);
        }
        if (IsNullable(type))
        {
            return string.Format(ComplexInitialValue, skipGetter, child, getter);
        }
        return readOnly ? string.Format(ReadOnlyInitialValue, readOnlyLeaf, getter) : getter;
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
