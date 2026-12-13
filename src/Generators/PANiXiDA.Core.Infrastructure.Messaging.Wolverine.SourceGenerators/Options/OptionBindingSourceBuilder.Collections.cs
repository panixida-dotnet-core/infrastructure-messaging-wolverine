using System.Text;

using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionBindingSourceBuilder
{
    private const string BindByteArray = $$"""
                var bytes = section.Value is null ? null : {{OptionBindingNames.ParseMethod}}(section, static value => global::System.Convert.FromBase64String(value));
                if (getInitialValue is not null) option = getInitialValue();
                if (bytes is not null)
                {
                    if (readOnly || (option is { Length: > 0 } && bytes.Length == 0)) return option;
                    hasNewValue = true;
                    return option is null ? bytes : global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Concat(option, bytes));
                }
                if (IsNullValue(section) || !{{AnyChildren}})
                {
                    hasNewValue = !readOnly && option is not { Length: > 0 };
                    return readOnly || option is { Length: > 0 } ? option : null;
                }

        """;

    private const string PreserveReadOnlySequence = "        if (readOnly) return option;\n";
    private const string PreserveMissingReadOnlySequence = "        if (readOnly && option is null) return option;\n";

    private const string CopyReadOnlySet = """
                hasNewValue = !readOnly;
                var items = new {0}();
                if (option is not null)
                {{
                    foreach ({1} existing in (global::System.Collections.IEnumerable)option) items.Add(existing);
                }}

        """;

    private const string InitializeSequence = $$"""
                hasNewValue = {0};
                option ??= {1};
                var items = ({{Collections}}{2}<{3}>)option;

        """;

    private const string EmptyInterfaceValue = "option is null && section.Value == string.Empty ? throw new global::System.ArgumentNullException(\"elementType\") : option";
    private const string EmptyArrayValue = "!readOnly && option is null && section.Value == string.Empty ? global::System.Array.Empty<{0}>() : option";

    private const string CopyExistingSequence = $$"""
                hasNewValue = true;
                var items = new {{Collections}}List<object>();
                if (option is not null)
                {
                    foreach (var existing in (global::System.Collections.IEnumerable)option) items.Add(existing);
                }

        """;

    private const string DeclareNullElement = "        var nullElement = false;\n";
    private const string RejectNullElement = "if (child.Value is null && !global::System.Linq.Enumerable.Any(child.GetChildren()) && ({0})) {{ nullElement = true; continue; }}\n" + ItemIndent;
    private const string CaptureItem = ", captureConvertedValue: item => rawValue = item";
    private const string DeclareRawValue = "object rawValue = null;\n" + ItemIndent;
    private const string BindSequenceElement = "var value = {0}(child, default, out var changed, out var itemConvertedNull, parentCollection: true, hasExistingValue: false{1}{2});\n" + ItemIndent;
    private const string RejectConvertedNull = "if (itemConvertedNull) { nullElement = true; continue; }\n" + ItemIndent;
    private const string CapturedItem = "itemConvertedNull ? null : rawValue ?? (object)value";
    private const string ValueVariable = "value";
    private const string AppendChangedItem = "if (changed) items.Add({0});";
    private const string ThrowInvalidArrayCast = "        if (nullElement) throw new global::System.InvalidCastException(\"At least one element in the source array could not be cast down to the destination array type.\");\n";
    private const string ReadOnlySetResult = "readOnly ? option : items";
    private const string CopySequenceToArray = "CopyToArray<{0}>(items)";
    private const string ReturnSequence = "        return {0};\n";
    private const string DictionaryType = Collections + "Dictionary<{0}, {1}>";

    private const string CopyReadOnlyDictionary = $$$"""
                if (readOnly && option is null) return option;
                hasNewValue = !readOnly;
                var items = new {0}();
                if (option is not null)
                {{
                    foreach ({{{Collections}}}KeyValuePair<{1}, {2}> entry in (global::System.Collections.IEnumerable)option)
                    {{
                        items.Add(entry.Key, entry.Value);
                    }}
                }}

        """;

    private const string InitializeDictionary = $$"""
                if (readOnly && option is null) return option;
                hasNewValue = {0};
                option ??= {1};
                var items = ({{Collections}}IDictionary<{2}, {3}>)option;

        """;

    private const string ReturnReadOnlyDictionary = "        return readOnly ? option : items;\n";
    private const string DictionaryLookup = "items.TryGetValue(key, out var current)";
    private const string StoreLookupResult = "existingValue = ";
    private const string HasCurrentValue = " && current.HasValue";
    private const string CurrentValueOrDefault = "(({0}) ? current : default)";
    private const string DeclareExistingValue = "var existingValue = false;\n" + ItemIndent;
    private const string ExistingValueArgument = ", hasExistingValue: existingValue";
    private const string NewPrimitiveValue = "changed && !existingValue";
    private const string ChangedVariable = "changed";
    private const string DeclareKey = "var key = {0};\n" + ItemIndent;
    private const string BindDictionaryValue = "var value = {0}(child, {1}, out var changed, parentCollection: true{2}{3});\n" + ItemIndent;
    private const string AssignDictionaryValue = "if ({0}) items[key] = value;";
    private const string StringKey = "child.Key";
    private const string ParseEnumKey = "global::System.Enum.Parse<{0}>(child.Key, ignoreCase: true)";
    private const string ParseIntegerKey = "({0})global::System.Convert.ChangeType(child.Key, typeof({0}), global::System.Globalization.CultureInfo.CurrentCulture)";

    private const string BeginEmptyCollection = $$"""
                if (!{{AnyChildren}})
                {
                    if (parentCollection && option is null && global::System.String.IsNullOrEmpty(section.Value))
                    {

        """;

    private const string ThrowEmptyCollection = "                throw new global::System.InvalidOperationException(\"Cannot construct this collection from an empty entry.\");\n";

    private const string CreateEmptyCollection = """
                        hasNewValue = true;
                        return {0};

        """;

    private const string EndEmptyCollection = """
                    }}
                    hasNewValue = !readOnly && option is null && global::System.String.IsNullOrEmpty(section.Value);
                    return {0};
                }}

        """;

    private const string BeginItemLoop = """
                foreach (var child in section.GetChildren())
                {
                    try
                    {

        """;

    private const string ItemIndent = "                ";
    private const string SkipUnconvertibleItem = "if (!global::System.String.IsNullOrEmpty(child.Value) && !global::System.Linq.Enumerable.Any(child.GetChildren()) && !({0})) continue;\n" + ItemIndent;

    private const string EndItemLoop = """

                    }
                    catch (global::System.Exception exception) when (exception is not UnsupportedRuntimeTypeException)
                    {
                    }
                }

        """;

    private void AppendSequence(StringBuilder body, ITypeSymbol type, ITypeSymbol element, bool copy)
    {
        var named = type as INamedTypeSymbol;
        var set = named is not null && (FindInterface(named, SetInterface) is not null ||
            FindInterface(named, ReadOnlySetInterface) is not null);
        var readOnlySet = named?.OriginalDefinition.ToDisplayString() == ReadOnlySetInterface;
        var setInterface = named?.OriginalDefinition.ToDisplayString() is SetInterface or ReadOnlySetInterface;
        if (setInterface && element.SpecialType != SpecialType.System_String && element.TypeKind != TypeKind.Enum)
        {
            body.Append(ReturnOption);
            return;
        }

        if (IsByteArray(type))
        {
            body.Append(BindByteArray);
        }

        AppendSequenceBody(body, type, element, copy, set, readOnlySet);
    }

    private void AppendSequenceBody(StringBuilder body, ITypeSymbol type, ITypeSymbol element, bool copy, bool set, bool readOnlySet)
    {
        var captureConversion = copy && GetCustomConverter(element) is not null;
        var elementName = Name(element);
        var named = type as INamedTypeSymbol;
        var concrete = Collections + (set ? nameof(HashSet<>) : nameof(List<>)) + GeneratedSource.TypeArguments(elementName);
        var create = named is not null && type.TypeKind != TypeKind.Interface ? Construction(named, methods[type]) : NewExpression + concrete + EmptyArguments;
        var empty = copy ? EmptyCopiedSequenceValue(type, elementName) : OptionVariable;
        AppendCollectionLeaf(body, type, create, empty);
        if (copy)
        {
            body.Append(PreserveReadOnlySequence);
        }
        else
        {
            body.Append(PreserveMissingReadOnlySequence);
        }

        if (readOnlySet)
        {
            body.AppendFormat(CopyReadOnlySet, concrete, elementName);
        }
        else if (copy)
        {
            body.Append(CopyExistingSequence);
        }
        else
        {
            var setInterface = type.OriginalDefinition.ToDisplayString() == SetInterface;
            var replacement = setInterface ? WritableCondition : MissingOption;
            var collectionInterface = setInterface ? nameof(ISet<>) : nameof(ICollection<>);
            body.AppendFormat(InitializeSequence, replacement, create, collectionInterface, elementName);
        }

        AppendSequenceItems(body, element, copy, readOnlySet, captureConversion);
    }

    private static string EmptyCopiedSequenceValue(ITypeSymbol type, string elementName)
        => type.TypeKind == TypeKind.Interface
            ? EmptyInterfaceValue
            : string.Format(EmptyArrayValue, elementName);

    private void AppendSequenceItems(StringBuilder body, ITypeSymbol element, bool copy, bool readOnlySet, bool captureConversion)
    {
        var scalarConversion = ScalarConversionCondition(element, ChildVariable);
        var nonNullableArray = copy && !captureConversion && element.IsValueType && !IsNullable(element) && scalarConversion != GeneratedSource.FalseLiteral;
        if (nonNullableArray)
        {
            body.Append(DeclareNullElement);
        }

        var rejectNull = nonNullableArray ? string.Format(RejectNullElement, scalarConversion) : string.Empty;
        var capture = captureConversion ? CaptureItem : string.Empty;
        var binding = captureConversion ? DeclareRawValue : string.Empty;
        binding += string.Format(BindSequenceElement, Build(element), ConversionArgument(element), capture);
        if (nonNullableArray)
        {
            binding += RejectConvertedNull;
        }
        var item = captureConversion ? CapturedItem : ValueVariable;
        AppendItems(body, element, rejectNull + binding + string.Format(AppendChangedItem, item));
        if (nonNullableArray)
        {
            body.Append(ThrowInvalidArrayCast);
        }

        var result = readOnlySet ? ReadOnlySetResult : OptionVariable;
        if (copy)
        {
            result = string.Format(CopySequenceToArray, Name(element));
        }

        body.AppendFormat(ReturnSequence, result);
    }

    private void AppendDictionary(StringBuilder body, INamedTypeSymbol type, INamedTypeSymbol dictionary)
    {
        const int keyTypeArgument = 0;
        const int valueTypeArgument = 1;
        var key = dictionary.TypeArguments[keyTypeArgument];
        var value = dictionary.TypeArguments[valueTypeArgument];
        var keyExpression = DictionaryKey(key);
        var readOnly = type.OriginalDefinition.ToDisplayString() == ReadOnlyDictionaryInterface;
        if (keyExpression is null && type.TypeKind == TypeKind.Interface)
        {
            body.Append(ReturnOption);
            return;
        }

        var concrete = string.Format(DictionaryType, Name(key), Name(value));
        var create = type.TypeKind == TypeKind.Interface ? NewExpression + concrete + EmptyArguments : Construction(type, methods[type]);
        AppendCollectionLeaf(body, type, create, OptionVariable);
        if (readOnly)
        {
            body.AppendFormat(CopyReadOnlyDictionary, concrete, Name(key), Name(value));
        }
        else
        {
            var replacement = type.OriginalDefinition.ToDisplayString() == DictionaryInterface ? WritableCondition : MissingOption;
            body.AppendFormat(InitializeDictionary, replacement, create, Name(key), Name(value));
        }

        if (keyExpression is not null)
        {
            AppendDictionaryItems(body, value, keyExpression);
        }
        body.Append(readOnly ? ReturnReadOnlyDictionary : ReturnOption);
    }

    private void AppendDictionaryItems(StringBuilder body, ITypeSymbol value, string keyExpression)
    {
        var primitive = IsPrimitiveScalar(value);
        var lookup = DictionaryLookup;
        if (value.IsValueType)
        {
            lookup = StoreLookupResult + lookup + (IsNullable(value) ? HasCurrentValue : string.Empty);
        }
        var initial = InitialValue(value, ChildVariable, string.Format(CurrentValueOrDefault, lookup));
        var existing = value.IsValueType ? DeclareExistingValue : string.Empty;
        var existingArgument = value.IsValueType ? ExistingValueArgument : string.Empty;
        var changed = primitive ? NewPrimitiveValue : ChangedVariable;
        var binding = string.Format(BindDictionaryValue, Build(value), initial, ConversionArgument(value), existingArgument);
        AppendItems(body, value, string.Format(DeclareKey, keyExpression) + existing + binding + string.Format(AssignDictionaryValue, changed));
    }

    private static string? DictionaryKey(ITypeSymbol key)
    {
        if (key.SpecialType == SpecialType.System_String)
        {
            return StringKey;
        }

        if (key.TypeKind == TypeKind.Enum)
        {
            return string.Format(ParseEnumKey, Name(key));
        }

        return key.SpecialType is SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or
            SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64
            ? string.Format(ParseIntegerKey, Name(key))
            : null;
    }

    private static void AppendCollectionLeaf(StringBuilder body, ITypeSymbol type, string creation, string empty)
    {
        body.Append(BeginEmptyCollection);
        if (type.TypeKind is TypeKind.Array or TypeKind.Interface)
        {
            body.Append(ThrowEmptyCollection);
        }
        else
        {
            body.AppendFormat(CreateEmptyCollection, creation);
        }

        body.AppendFormat(EndEmptyCollection, empty);
    }

    private void AppendItems(StringBuilder body, ITypeSymbol element, string binding)
    {
        body.Append(BeginItemLoop);
        AppendConversionProbe(body, element);
        body.Append(ItemIndent);
        var scalarConversion = ScalarConversionCondition(element, ChildVariable);
        if (scalarConversion != GeneratedSource.TrueLiteral)
        {
            body.AppendFormat(SkipUnconvertibleItem, scalarConversion);
        }

        body.Append(binding).Append(EndItemLoop);
    }
}
