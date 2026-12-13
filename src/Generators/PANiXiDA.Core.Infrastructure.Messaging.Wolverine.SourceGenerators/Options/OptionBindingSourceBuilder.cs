using System.Text;

using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionBindingSourceBuilder(Compilation compilation, INamedTypeSymbol? keyNameAttribute, int optionIndex)
{
    private const string Section = "global::Microsoft.Extensions.Configuration.IConfigurationSection";
    private const string Collections = "global::System.Collections.Generic.";
    private const string AnyChildren = "global::System.Linq.Enumerable.Any(section.GetChildren())";
    private const string ReturnOption = "        return option;\n";
    private const string NewExpression = "new ";
    private const string EmptyArguments = "()";
    private const string MethodNameFormat = "{0}{1}_{2}";
    private const string ReferenceModifier = "ref ";
    private const string EndBlock = "        }\n";
    private const string MissingOption = "option is null";
    private const string BindMethodPrefix = "Bind";
    private const string DefaultValue = "default";
    private const string OptionVariable = "option";
    private const string ChildVariable = "child";
    private const string ConversionVariable = "scalarConversion";
    private const string WritableCondition = "!readOnly";
    private const string DictionaryInterface = "System.Collections.Generic.IDictionary<TKey, TValue>";
    private const string ReadOnlyDictionaryInterface = "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>";
    private const string ReadOnlyListInterface = "System.Collections.Generic.IReadOnlyList<T>";
    private const string ReadOnlyCollectionInterface = "System.Collections.Generic.IReadOnlyCollection<T>";
    private const string CollectionInterface = "System.Collections.Generic.ICollection<T>";
    private const string ListInterface = "System.Collections.Generic.IList<T>";
    private const string SetInterface = "System.Collections.Generic.ISet<T>";
    private const string EnumerableInterface = "System.Collections.Generic.IEnumerable<T>";
    private const string ReadOnlySetInterface = "System.Collections.Generic.IReadOnlySet<T>";
    private const string Accessor = "global::System.Runtime.CompilerServices.UnsafeAccessor";
    private const string AccessorKind = "global::System.Runtime.CompilerServices.UnsafeAccessorKind.";
    private const string RecursiveModelError = "recursive generic model '{0}' expands beyond the supported type complexity";
    private const string ConcreteModelError = "type '{0}' must be a concrete configuration model; object, dynamic and abstract models are not supported";
    private const string InaccessibleModelError = "type '{0}' must be accessible to generated code";
    private const string CommonParameters = "bool readOnly = false, bool parentCollection = false, bool? conversionProbe = null, bool hasExistingValue = true";
    private const string ByteArrayParameter = ", global::System.Func<byte[]> getInitialValue = null";
    private const string ConverterParameters = ", global::System.Action<object> captureConvertedValue = null, bool validateAssignment = false";
    private const string CommonArguments = "readOnly, parentCollection, conversionProbe, hasExistingValue";
    private const string ByteArrayArgument = ", getInitialValue";
    private const string ConverterArguments = ", captureConvertedValue, validateAssignment";

    private const string BinderOverloads = $$"""
            private static {0} {1}({{Section}} section, {0} option, {2})
                => {1}(section, option, out _, {3});
            private static {0} {1}({{Section}} section, {0} option, out bool hasNewValue, {2})
                => {1}(section, option, out hasNewValue, out _, {3});

        """;

    private const string BinderImplementation = $$$"""
            private static {0} {1}({{{Section}}} section, {0} option, out bool hasNewValue, out bool convertedNull, {2})
            {{
                convertedNull = false;
                hasNewValue = {3};

        """;

    private const string BindNullableNull = "        if (IsNullValue(section)) { convertedNull = true; return readOnly ? option : default; }\n";
    private const string NullableNullTest = "global::System.String.IsNullOrEmpty(section.Value)";
    private const string ScalarNullTest = "section.Value is null";

    private const string BindScalar = $$"""
                convertedNull = {0};
                var convertedValue = convertedNull ? default({1}) : {{OptionBindingNames.ParseMethod}}(section, static value => {2});
                if (readOnly) return option;
                hasNewValue = true;
                return convertedValue;

        """;

    private const string BindConvertedValue = $$$"""
                if (section.Value is not null || IsNullValue(section) || !{{{AnyChildren}}})
                {{
                    global::System.ComponentModel.TypeConverter converter = {0};
                    if ((conversionProbe ??= converter.CanConvertFrom(typeof(string))) == true)
                    {{
                        var convertedValue = {1} ? null : ConvertValue<{2}>(section, converter);
                        convertedNull = convertedValue is null;
                        captureConvertedValue?.Invoke(convertedValue);
                        if (readOnly) return option;
                        hasNewValue = true;
                        if (convertedNull || captureConvertedValue is not null) return default;
                        return validateAssignment ? CastAssignedValue<{2}>(convertedValue, typeof({3})) : ({2})convertedValue;
                    }}
                }}

        """;

    private const string BeginScalarChildren = $$"""
                if (section.Value is null && !IsNullValue(section) && {{AnyChildren}})
                {

        """;

    private const string BindNullableChildren = """
                    if (readOnly && !option.HasValue) return option;
                    var boundValue = {0}(section, option.GetValueOrDefault(), readOnly: readOnly);
                    return readOnly ? option : boundValue;

        """;

    private const string CreateScalarInstance = """
                    if (option is null)
                    {{
                        if (readOnly) return option;
                        hasNewValue = true;
                        option = {0};
                    }}

        """;

    private const string ReturnSection = """
                hasNewValue = !readOnly;
                return readOnly ? option : section;

        """;

    private const string BindNullableValue = $$"""
                if (readOnly && !option.HasValue) return option;
                if (section.Value == string.Empty) return readOnly ? option : default;
                if (!{{AnyChildren}}) return section.Value is null && !readOnly ? default : option;
                var boundValue = {0}(section, option.GetValueOrDefault(), conversionProbe: conversionProbe, hasExistingValue: option.HasValue);
                return readOnly ? option : boundValue;

        """;

    private const string ArrayRankError = "array '{0}' must be one-dimensional";
    private const string UnsupportedModelError = "type '{0}' is not a supported configuration value";
    private const string UnsupportedInterfaceError = "interface '{0}' must be replaced with a concrete configuration model or a supported collection interface";
    private const string MissingValue = "!hasExistingValue";

    private const string CreateCollectionElement = $$$"""
                if (!{{{AnyChildren}}})
                {{
                    if (parentCollection && !readOnly && {0} && global::System.String.IsNullOrEmpty(section.Value))
                    {{
                        hasNewValue = true;
                        return {1};
                    }}

        """;

    private const string MarkMissingReference = "            hasNewValue = !readOnly && option is null && global::System.String.IsNullOrEmpty(section.Value);\n";

    private const string ReturnLeaf = """
                    return option;
                }

        """;

    private const string TrackCreation = "        var created = option is null;\n";

    private const string CreateReference = """
                if (option is null)
                {{
                    if (readOnly) return option;
                    hasNewValue = true;
                    option = {0};
                }}

        """;

    private const string InitializeValue = "        if (!hasExistingValue) option = {0};\n";

    private const string CheckRuntimeType = """
                if (option is not null)
                {{
                    var runtimeType = ((object)option).GetType();
                    if (runtimeType != typeof({0}))
                        throw new UnsupportedRuntimeTypeException(runtimeType, typeof({0}), section.Path);
                }}

        """;

    private static readonly HashSet<string> SupportedCollectionInterfaces = new(StringComparer.Ordinal)
    {
        DictionaryInterface,
        ReadOnlyDictionaryInterface,
        EnumerableInterface,
        ReadOnlyListInterface,
        ReadOnlyCollectionInterface,
        CollectionInterface,
        ListInterface,
        SetInterface,
        ReadOnlySetInterface,
    };
    private readonly Dictionary<ITypeSymbol, string> methods = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ITypeSymbol> activeDefinitions = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<string, string> converterMethods = new(StringComparer.Ordinal);
    private readonly StringBuilder source = new();

    internal string? Error { get; private set; }

    internal string Complete() => source.ToString();

    internal string Build(ITypeSymbol type)
    {
        if (Error is not null)
        {
            return string.Empty;
        }

        type = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        if (methods.TryGetValue(type, out var existing))
        {
            return existing;
        }

        var name = string.Format(MethodNameFormat, BindMethodPrefix, optionIndex, methods.Count);
        methods.Add(type, name);
        var definition = type.OriginalDefinition;
        var added = activeDefinitions.Add(definition);
        var remaining = GenericTypeBudget.MaxRecursiveTypeNodes;
        if (!added && !GenericTypeBudget.TryConsume(type, ref remaining))
        {
            Error = string.Format(RecursiveModelError, definition);
            return name;
        }

        var body = new StringBuilder();
        string? converter = null;
        if (type.SpecialType == SpecialType.System_Object || type.TypeKind == TypeKind.Dynamic ||
            type is { TypeKind: TypeKind.Class, IsAbstract: true })
        {
            Error = string.Format(ConcreteModelError, type);
        }
        else if (type.IsRefLikeType || !compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))
        {
            Error = string.Format(InaccessibleModelError, type);
        }
        else
        {
            converter = GetCustomConverter(type);
            AppendBody(body, type, name, converter);
        }
        if (added)
        {
            activeDefinitions.Remove(definition);
        }

        var byteArray = IsByteArray(type);
        var arguments = CommonParameters +
            (byteArray ? ByteArrayParameter : string.Empty) +
            (converter is not null ? ConverterParameters : string.Empty);
        var forwarded = CommonArguments +
            (byteArray ? ByteArrayArgument : string.Empty) +
            (converter is not null ? ConverterArguments : string.Empty);
        var typeName = Name(type);
        var hasNewValue = type.IsValueType ? WritableCondition : GeneratedSource.FalseLiteral;
        source.AppendFormat(BinderOverloads, typeName, name, arguments, forwarded)
            .AppendFormat(BinderImplementation, typeName, name, arguments, hasNewValue)
            .Append(body).Append(GeneratedSource.EndMethod);
        return name;
    }

    private void AppendBody(StringBuilder body, ITypeSymbol type, string method, string? converter)
    {
        if (IsNullable(type))
        {
            body.Append(BindNullableNull);
        }
        var conversion = converter is null ? GetConversion(type) : null;
        if (conversion is not null)
        {
            AppendScalarChildren(body, type, method);
            var nullTest = IsNullable(type) ? NullableNullTest : ScalarNullTest;
            body.AppendFormat(BindScalar, nullTest, Name(type), conversion);
            return;
        }

        if (converter is not null)
        {
            var nullTest = IsNullable(type) ? NullableNullTest : ScalarNullTest;
            var convertedType = IsNullable(type) ? ((INamedTypeSymbol)type).TypeArguments[0] : type;
            body.AppendFormat(BindConvertedValue, converter, nullTest, Name(convertedType), Name(type));
        }

        AppendComplexBody(body, type, method);
    }

    private void AppendScalarChildren(StringBuilder body, ITypeSymbol type, string method)
    {
        body.Append(BeginScalarChildren);
        if (IsNullable(type))
        {
            var underlying = ((INamedTypeSymbol)type).TypeArguments[0];
            body.AppendFormat(BindNullableChildren, Build(underlying));
        }
        else
        {
            var named = (INamedTypeSymbol)type;
            if (type.IsReferenceType)
            {
                AppendRuntimeTypeCheck(body, named);
                var creation = Construction(named, method);
                body.AppendFormat(CreateScalarInstance, creation);
            }
            AppendProperties(body, named, method, []);
        }
        body.Append(EndBlock);
    }

    private void AppendComplexBody(StringBuilder body, ITypeSymbol type, string method)
    {
        if (Name(type) == Section)
        {
            body.Append(ReturnSection);
        }
        else if (IsNullable(type))
        {
            var underlying = ((INamedTypeSymbol)type).TypeArguments[0];
            body.AppendFormat(BindNullableValue, Build(underlying));
        }
        else if (type is IArrayTypeSymbol array)
        {
            if (array.Rank != 1)
            {
                Error = string.Format(ArrayRankError, type);
                return;
            }

            AppendSequence(body, type, array.ElementType, copy: true);
        }
        else if (type is INamedTypeSymbol named)
        {
            AppendNamedBody(body, named, method);
        }
        else
        {
            Error = string.Format(UnsupportedModelError, type);
        }
    }

    private void AppendNamedBody(StringBuilder body, INamedTypeSymbol type, string method)
    {
        var definition = type.OriginalDefinition.ToDisplayString();
        if (type.TypeKind == TypeKind.Interface && !SupportedCollectionInterfaces.Contains(definition))
        {
            Error = string.Format(UnsupportedInterfaceError, type);
            return;
        }

        var dictionary = FindInterface(type, DictionaryInterface) ??
            (definition == ReadOnlyDictionaryInterface ? type : null);
        if (dictionary is not null)
        {
            AppendDictionary(body, type, dictionary);
            return;
        }

        var copy = definition is EnumerableInterface or
            ReadOnlyListInterface or ReadOnlyCollectionInterface;
        var sequence = FindInterface(type, type.TypeKind == TypeKind.Interface
            ? EnumerableInterface : CollectionInterface);
        if (sequence is not null)
        {
            AppendSequence(body, type, sequence.TypeArguments[0], copy);
            return;
        }

        var creation = Construction(type, method);
        body.AppendFormat(CreateCollectionElement, type.IsReferenceType ? MissingOption : MissingValue, creation)
            .Append(type.IsReferenceType ? MarkMissingReference : string.Empty)
            .Append(ReturnLeaf);
        AppendRuntimeTypeCheck(body, type);
        var constructor = GetConstructor(type);
        var parameters = constructor?.Parameters.Select(parameter => parameter.Name).ToArray() ?? [];
        if (type.IsReferenceType)
        {
            if (parameters.Length > 0)
            {
                body.Append(TrackCreation);
            }

            body.AppendFormat(CreateReference, creation);
        }
        else
        {
            body.AppendFormat(InitializeValue, creation);
        }

        AppendProperties(body, type, method, parameters);
    }

    private static void AppendRuntimeTypeCheck(StringBuilder body, INamedTypeSymbol type)
    {
        if (type.IsSealed || type.IsValueType)
        {
            return;
        }

        body.AppendFormat(CheckRuntimeType, Name(type));
    }

    private static INamedTypeSymbol? FindInterface(INamedTypeSymbol type, string name)
    {
        return type.AllInterfaces.Prepend(type).FirstOrDefault(candidate => candidate.OriginalDefinition.ToDisplayString() == name);
    }

    private static bool IsNullable(ITypeSymbol type)
    {
        return type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };
    }

    private static string Name(ITypeSymbol type)
    {
        return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }
}
