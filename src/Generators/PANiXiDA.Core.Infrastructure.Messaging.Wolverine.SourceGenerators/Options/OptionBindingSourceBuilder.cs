using System.Text;

using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionBindingSourceBuilder(Compilation compilation, INamedTypeSymbol? keyNameAttribute, int optionIndex)
{
    private const string Section = "global::Microsoft.Extensions.Configuration.IConfigurationSection";
    private const string Collections = "global::System.Collections.Generic.";
    private const string AnyChildren = "global::System.Linq.Enumerable.Any(section.GetChildren())";
    private const string ReturnOption = "        return option;\n";
    private const string EndMethod = "    }\n";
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

        var name = $"{BindMethodPrefix}{optionIndex}_{methods.Count}";
        methods.Add(type, name);
        var definition = type.OriginalDefinition;
        var added = activeDefinitions.Add(definition);
        var remaining = GenericTypeBudget.MaxRecursiveTypeNodes;
        if (!added && !GenericTypeBudget.TryConsume(type, ref remaining))
        {
            Error = $"recursive generic model '{definition}' expands beyond the supported type complexity";
            return name;
        }

        var body = new StringBuilder();
        string? converter = null;
        if (type.SpecialType == SpecialType.System_Object || type.TypeKind == TypeKind.Dynamic ||
            type is { TypeKind: TypeKind.Class, IsAbstract: true })
        {
            Error = $"type '{type}' must be a concrete configuration model; object, dynamic and abstract models are not supported";
        }
        else if (type.IsRefLikeType || !compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))
        {
            Error = $"type '{type}' must be accessible to generated code";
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
        var arguments = "bool readOnly = false, bool parentCollection = false, bool? conversionProbe = null, bool hasExistingValue = true" +
            (byteArray ? ", global::System.Func<byte[]> getInitialValue = null" : string.Empty) +
            (converter is not null ? ", global::System.Action<object> captureConvertedValue = null, bool validateAssignment = false" : string.Empty);
        var forwarded = "readOnly, parentCollection, conversionProbe, hasExistingValue" +
            (byteArray ? ", getInitialValue" : string.Empty) +
            (converter is not null ? ", captureConvertedValue, validateAssignment" : string.Empty);
        source.Append($"    private static {Name(type)} {name}({Section} section, {Name(type)} option, {arguments})\n")
            .Append($"        => {name}(section, option, out _, {forwarded});\n")
            .Append($"    private static {Name(type)} {name}({Section} section, {Name(type)} option, out bool hasNewValue, {arguments})\n")
            .Append($"        => {name}(section, option, out hasNewValue, out _, {forwarded});\n")
            .Append($"    private static {Name(type)} {name}({Section} section, {Name(type)} option, out bool hasNewValue, out bool convertedNull, {arguments})\n    {{\n")
            .Append("        convertedNull = false;\n")
            .Append($"        hasNewValue = {(type.IsValueType ? WritableCondition : GeneratedSource.FalseLiteral)};\n")
            .Append(body).Append(EndMethod);
        return name;
    }

    private void AppendBody(StringBuilder body, ITypeSymbol type, string method, string? converter)
    {
        if (IsNullable(type))
        {
            body.Append("        if (IsNullValue(section)) { convertedNull = true; return readOnly ? option : default; }\n");
        }
        var conversion = converter is null ? GetConversion(type) : null;
        if (conversion is not null)
        {
            AppendScalarChildren(body, type, method);
            var nullTest = IsNullable(type) ? "global::System.String.IsNullOrEmpty(section.Value)" : "section.Value is null";
            body.Append($"        convertedNull = {nullTest};\n        var convertedValue = convertedNull ? default({Name(type)}) : {OptionBindingNames.ParseMethod}(section, static value => {conversion});\n")
                .Append("        if (readOnly) return option;\n        hasNewValue = true;\n        return convertedValue;\n");
            return;
        }

        if (converter is not null)
        {
            var nullTest = IsNullable(type) ? "global::System.String.IsNullOrEmpty(section.Value)" : "section.Value is null";
            var convertedType = IsNullable(type) ? ((INamedTypeSymbol)type).TypeArguments[0] : type;
            body.Append($"        if (section.Value is not null || IsNullValue(section) || !{AnyChildren})\n        {{\n            global::System.ComponentModel.TypeConverter converter = {converter};\n")
                .Append("            if ((conversionProbe ??= converter.CanConvertFrom(typeof(string))) == true)\n            {\n")
                .Append($"                var convertedValue = {nullTest} ? null : ConvertValue<{Name(convertedType)}>(section, converter);\n")
                .Append("                convertedNull = convertedValue is null;\n                captureConvertedValue?.Invoke(convertedValue);\n")
                .Append("                if (readOnly) return option;\n                hasNewValue = true;\n")
                .Append("                if (convertedNull || captureConvertedValue is not null) return default;\n")
                .Append($"                return validateAssignment ? CastAssignedValue<{Name(convertedType)}>(convertedValue, typeof({Name(type)})) : ({Name(convertedType)})convertedValue;\n            }}\n        }}\n");
        }

        AppendComplexBody(body, type, method);
    }

    private void AppendScalarChildren(StringBuilder body, ITypeSymbol type, string method)
    {
        body.Append($"        if (section.Value is null && !IsNullValue(section) && {AnyChildren})\n        {{\n");
        if (IsNullable(type))
        {
            var underlying = ((INamedTypeSymbol)type).TypeArguments[0];
            body.Append($"            if (readOnly && !option.HasValue) return option;\n            var boundValue = {Build(underlying)}(section, option.GetValueOrDefault(), readOnly: readOnly);\n            return readOnly ? option : boundValue;\n");
        }
        else
        {
            var named = (INamedTypeSymbol)type;
            if (type.IsReferenceType)
            {
                AppendRuntimeTypeCheck(body, named);
                var creation = Construction(named, method);
                body.Append($"            if (option is null)\n            {{\n                if (readOnly) return option;\n                hasNewValue = true;\n                option = {creation};\n            }}\n");
            }
            AppendProperties(body, named, method, []);
        }
        body.Append("        }\n");
    }

    private void AppendComplexBody(StringBuilder body, ITypeSymbol type, string method)
    {
        if (Name(type) == Section)
        {
            body.Append("        hasNewValue = !readOnly;\n        return readOnly ? option : section;\n");
        }
        else if (IsNullable(type))
        {
            var underlying = ((INamedTypeSymbol)type).TypeArguments[0];
            body.Append("        if (readOnly && !option.HasValue) return option;\n        if (section.Value == string.Empty) return readOnly ? option : default;\n")
                .Append($"        if (!{AnyChildren}) return section.Value is null && !readOnly ? default : option;\n")
                .Append($"        var boundValue = {Build(underlying)}(section, option.GetValueOrDefault(), conversionProbe: conversionProbe, hasExistingValue: option.HasValue);\n        return readOnly ? option : boundValue;\n");
        }
        else if (type is IArrayTypeSymbol array)
        {
            if (array.Rank != 1)
            {
                Error = $"array '{type}' must be one-dimensional";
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
            Error = $"type '{type}' is not a supported configuration value";
        }
    }

    private void AppendNamedBody(StringBuilder body, INamedTypeSymbol type, string method)
    {
        var definition = type.OriginalDefinition.ToDisplayString();
        if (type.TypeKind == TypeKind.Interface && !SupportedCollectionInterfaces.Contains(definition))
        {
            Error = $"interface '{type}' must be replaced with a concrete configuration model or a supported collection interface";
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
        body.Append($"        if (!{AnyChildren})\n        {{\n")
            .Append($"            if (parentCollection && !readOnly && {(type.IsReferenceType ? "option is null" : "!hasExistingValue")} && global::System.String.IsNullOrEmpty(section.Value))\n            {{\n                hasNewValue = true;\n                return {creation};\n            }}\n")
            .Append(type.IsReferenceType ? "            hasNewValue = !readOnly && option is null && global::System.String.IsNullOrEmpty(section.Value);\n" : string.Empty)
            .Append("            return option;\n        }\n");
        AppendRuntimeTypeCheck(body, type);
        var constructor = GetConstructor(type);
        var parameters = constructor?.Parameters.Select(parameter => parameter.Name).ToArray() ?? [];
        if (type.IsReferenceType)
        {
            if (parameters.Length > 0)
            {
                body.Append("        var created = option is null;\n");
            }

            body.Append("        if (option is null)\n        {\n            if (readOnly) return option;\n            hasNewValue = true;\n")
                .Append("            option = ").Append(creation).Append(";\n        }\n");
        }
        else
        {
            body.Append($"        if (!hasExistingValue) option = {creation};\n");
        }

        AppendProperties(body, type, method, parameters);
    }

    private static void AppendRuntimeTypeCheck(StringBuilder body, INamedTypeSymbol type)
    {
        if (type.IsSealed || type.IsValueType)
        {
            return;
        }

        body.Append("        if (option is not null)\n        {\n            var runtimeType = ((object)option).GetType();\n");
        body.Append($"            if (runtimeType != typeof({Name(type)}))\n")
            .Append($"                throw new UnsupportedRuntimeTypeException(runtimeType, typeof({Name(type)}), section.Path);\n        }}\n");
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
