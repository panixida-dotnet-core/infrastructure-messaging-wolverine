using System.Text;

using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionBindingSourceBuilder
{
    private const string MissingOption = "option is null";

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
            body.Append($"        var bytes = section.Value is null ? null : {OptionBindingNames.ParseMethod}(section, static value => global::System.Convert.FromBase64String(value));\n")
                .Append("        if (getInitialValue is not null) option = getInitialValue();\n        if (bytes is not null)\n        {\n")
                .Append("            if (readOnly || (option is { Length: > 0 } && bytes.Length == 0)) return option;\n            hasNewValue = true;\n")
                .Append("            return option is null ? bytes : global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Concat(option, bytes));\n        }\n")
                .Append($"        if (IsNullValue(section) || !{AnyChildren})\n        {{\n            hasNewValue = !readOnly && option is not {{ Length: > 0 }};\n            return readOnly || option is {{ Length: > 0 }} ? option : null;\n        }}\n");
        }

        AppendSequenceBody(body, type, element, copy, set, readOnlySet);
    }

    private void AppendSequenceBody(StringBuilder body, ITypeSymbol type, ITypeSymbol element, bool copy, bool set, bool readOnlySet)
    {
        var captureConversion = copy && GetCustomConverter(element) is not null;
        var elementName = Name(element);
        var named = type as INamedTypeSymbol;
        var concrete = Collections + (set ? nameof(HashSet<>) : nameof(List<>)) + "<" + elementName + ">";
        var create = named is not null && type.TypeKind != TypeKind.Interface ? Construction(named, methods[type]) : "new " + concrete + "()";
        var empty = copy ? EmptyCopiedSequenceValue(type, elementName) : OptionVariable;
        AppendCollectionLeaf(body, type, create, empty);
        if (copy)
        {
            body.Append("        if (readOnly) return option;\n");
        }
        else
        {
            body.Append("        if (readOnly && option is null) return option;\n");
        }

        if (readOnlySet)
        {
            body.Append($"        hasNewValue = !readOnly;\n        var items = new {concrete}();\n")
                .Append($"        if (option is not null)\n        {{\n            foreach ({elementName} existing in (global::System.Collections.IEnumerable)option) items.Add(existing);\n        }}\n");
        }
        else if (copy)
        {
            AppendCopiedSequence(body);
        }
        else
        {
            var setInterface = type.OriginalDefinition.ToDisplayString() == SetInterface;
            var replacement = setInterface ? WritableCondition : MissingOption;
            var collectionInterface = setInterface ? nameof(ISet<>) : nameof(ICollection<>);
            body.Append($"        hasNewValue = {replacement};\n        option ??= {create};\n        var items = ({Collections}{collectionInterface}<{elementName}>)option;\n");
        }

        AppendSequenceItems(body, element, copy, readOnlySet, captureConversion);
    }

    private static string EmptyCopiedSequenceValue(ITypeSymbol type, string elementName)
        => type.TypeKind == TypeKind.Interface
            ? "option is null && section.Value == string.Empty ? throw new global::System.ArgumentNullException(\"elementType\") : option"
            : $"!readOnly && option is null && section.Value == string.Empty ? global::System.Array.Empty<{elementName}>() : option";

    private static void AppendCopiedSequence(StringBuilder body)
    {
        body.Append($"        hasNewValue = true;\n        var items = new {Collections}List<object>();\n")
            .Append("        if (option is not null)\n        {\n            foreach (var existing in (global::System.Collections.IEnumerable)option) items.Add(existing);\n        }\n");
    }

    private void AppendSequenceItems(StringBuilder body, ITypeSymbol element, bool copy, bool readOnlySet, bool captureConversion)
    {
        var scalarConversion = ScalarConversionCondition(element, ChildVariable);
        var nonNullableArray = copy && !captureConversion && element.IsValueType && !IsNullable(element) && scalarConversion != GeneratedSource.FalseLiteral;
        if (nonNullableArray)
        {
            body.Append("        var nullElement = false;\n");
        }

        var rejectNull = nonNullableArray ? $"if (child.Value is null && !global::System.Linq.Enumerable.Any(child.GetChildren()) && ({scalarConversion})) {{ nullElement = true; continue; }}\n                " : string.Empty;
        var capture = captureConversion ? ", captureConvertedValue: item => rawValue = item" : string.Empty;
        var binding = captureConversion ? "object rawValue = null;\n                " : string.Empty;
        binding += $"var value = {Build(element)}(child, default, out var changed, out var itemConvertedNull, parentCollection: true, hasExistingValue: false{ConversionArgument(element)}{capture});\n                ";
        if (nonNullableArray)
        {
            binding += "if (itemConvertedNull) { nullElement = true; continue; }\n                ";
        }
        var item = captureConversion ? "itemConvertedNull ? null : rawValue ?? (object)value" : "value";
        AppendItems(body, element, rejectNull + binding + $"if (changed) items.Add({item});");
        if (nonNullableArray)
        {
            body.Append("        if (nullElement) throw new global::System.InvalidCastException(\"At least one element in the source array could not be cast down to the destination array type.\");\n");
        }

        var result = readOnlySet ? "readOnly ? option : items" : OptionVariable;
        if (copy)
        {
            result = $"CopyToArray<{Name(element)}>(items)";
        }

        body.Append($"        return {result};\n");
    }

    private void AppendDictionary(StringBuilder body, INamedTypeSymbol type, INamedTypeSymbol dictionary)
    {
        var key = dictionary.TypeArguments[0];
        var value = dictionary.TypeArguments[1];
        var keyExpression = DictionaryKey(key);
        var readOnly = type.OriginalDefinition.ToDisplayString() == ReadOnlyDictionaryInterface;
        if (keyExpression is null && type.TypeKind == TypeKind.Interface)
        {
            body.Append(ReturnOption);
            return;
        }

        var concrete = $"{Collections}Dictionary<{Name(key)}, {Name(value)}>";
        var create = type.TypeKind == TypeKind.Interface ? "new " + concrete + "()" : Construction(type, methods[type]);
        AppendCollectionLeaf(body, type, create, OptionVariable);
        if (readOnly)
        {
            body.Append($"        if (readOnly && option is null) return option;\n        hasNewValue = !readOnly;\n        var items = new {concrete}();\n")
                .Append($"        if (option is not null)\n        {{\n            foreach ({Collections}KeyValuePair<{Name(key)}, {Name(value)}> entry in (global::System.Collections.IEnumerable)option)\n            {{\n                items.Add(entry.Key, entry.Value);\n            }}\n        }}\n");
        }
        else
        {
            var replacement = type.OriginalDefinition.ToDisplayString() == DictionaryInterface ? WritableCondition : MissingOption;
            body.Append($"        if (readOnly && option is null) return option;\n        hasNewValue = {replacement};\n        option ??= {create};\n")
                .Append($"        var items = ({Collections}IDictionary<{Name(key)}, {Name(value)}>)option;\n");
        }

        if (keyExpression is not null)
        {
            AppendDictionaryItems(body, value, keyExpression);
        }
        body.Append(readOnly ? "        return readOnly ? option : items;\n" : ReturnOption);
    }

    private void AppendDictionaryItems(StringBuilder body, ITypeSymbol value, string keyExpression)
    {
        var primitive = IsPrimitiveScalar(value);
        var lookup = "items.TryGetValue(key, out var current)";
        if (value.IsValueType)
        {
            lookup = "existingValue = " + lookup + (IsNullable(value) ? " && current.HasValue" : string.Empty);
        }
        var initial = InitialValue(value, ChildVariable, $"(({lookup}) ? current : default)");
        var existing = value.IsValueType ? "var existingValue = false;\n                " : string.Empty;
        var existingArgument = value.IsValueType ? ", hasExistingValue: existingValue" : string.Empty;
        var changed = primitive ? "changed && !existingValue" : "changed";
        AppendItems(body, value, $"var key = {keyExpression};\n                {existing}var value = {Build(value)}(child, {initial}, out var changed, parentCollection: true{ConversionArgument(value)}{existingArgument});\n                if ({changed}) items[key] = value;");
    }

    private static string? DictionaryKey(ITypeSymbol key)
    {
        if (key.SpecialType == SpecialType.System_String)
        {
            return "child.Key";
        }

        if (key.TypeKind == TypeKind.Enum)
        {
            return $"global::System.Enum.Parse<{Name(key)}>(child.Key, ignoreCase: true)";
        }

        return key.SpecialType is SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or
            SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64
            ? $"({Name(key)})global::System.Convert.ChangeType(child.Key, typeof({Name(key)}), global::System.Globalization.CultureInfo.CurrentCulture)"
            : null;
    }

    private static void AppendCollectionLeaf(StringBuilder body, ITypeSymbol type, string creation, string empty)
    {
        body.Append($"        if (!{AnyChildren})\n        {{\n            if (parentCollection && option is null && global::System.String.IsNullOrEmpty(section.Value))\n            {{\n");
        if (type.TypeKind is TypeKind.Array or TypeKind.Interface)
        {
            body.Append("                throw new global::System.InvalidOperationException(\"Cannot construct this collection from an empty entry.\");\n");
        }
        else
        {
            body.Append($"                hasNewValue = true;\n                return {creation};\n");
        }

        body.Append($"            }}\n            hasNewValue = !readOnly && option is null && global::System.String.IsNullOrEmpty(section.Value);\n            return {empty};\n        }}\n");
    }

    private void AppendItems(StringBuilder body, ITypeSymbol element, string binding)
    {
        body.Append("        foreach (var child in section.GetChildren())\n        {\n            try\n            {\n");
        AppendConversionProbe(body, element);
        body.Append("                ");
        var scalarConversion = ScalarConversionCondition(element, ChildVariable);
        if (scalarConversion != GeneratedSource.TrueLiteral)
        {
            body.Append($"if (!global::System.String.IsNullOrEmpty(child.Value) && !global::System.Linq.Enumerable.Any(child.GetChildren()) && !({scalarConversion})) continue;\n                ");
        }

        body.Append(binding).Append("\n            }\n            catch (global::System.Exception exception) when (exception is not UnsupportedRuntimeTypeException)\n            {\n            }\n        }\n");
    }
}
