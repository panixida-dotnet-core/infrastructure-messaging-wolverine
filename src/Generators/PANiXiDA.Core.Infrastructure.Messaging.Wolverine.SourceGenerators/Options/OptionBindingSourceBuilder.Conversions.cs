using System.Text;

using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionBindingSourceBuilder
{
    private void AppendConversionProbe(StringBuilder body, ITypeSymbol type, string variable = ConversionVariable)
    {
        if (GetCustomConverter(type) is not null)
        {
            body.Append($"        bool? {variable} = null;\n");
        }
    }

    private string ConversionArgument(ITypeSymbol type, string variable = ConversionVariable, bool validateAssignment = false)
    {
        var assignment = validateAssignment ? ", validateAssignment: true" : string.Empty;
        return GetCustomConverter(type) is null ? string.Empty : $", conversionProbe: {variable}{assignment}";
    }

    private string ScalarConversionCondition(ITypeSymbol type, string section, string probe = ConversionVariable)
    {
        var converter = GetCustomConverter(type);
        if (converter is not null)
        {
            var nullValue = IsNullable(type) ? $"global::System.String.IsNullOrEmpty({section}.Value) || " : string.Empty;
            return $"{nullValue}({probe} ??= ((global::System.ComponentModel.TypeConverter){converter}).CanConvertFrom(typeof(string))) == true";
        }

        return CanConvertScalar(type) ? "true" : FalseLiteral;
    }

    private string? GetCustomConverter(ITypeSymbol type)
    {
        var converter = OptionTypeConverter.GetConstruction(type, compilation, out var error);
        if (error is not null)
        {
            Error = error;
        }

        if (converter is null)
        {
            return null;
        }

        if (!converterMethods.TryGetValue(converter, out var method))
        {
            method = $"CreateConverter{optionIndex}_{converterMethods.Count}";
            converterMethods.Add(converter, method);
            source.Append($"    private static global::System.ComponentModel.TypeConverter {method}()\n    {{\n");
            AppendInvocation(source, $"return {converter};");
            source.Append(EndMethod);
        }

        var convertedType = IsNullable(type) ? ((INamedTypeSymbol)type).TypeArguments[0] : type;
        return $"{OptionBindingNames.QualifiedRegistry}.GetConverter<{Name(convertedType)}>(static () => {method}())";
    }

    private static bool CanConvertScalar(ITypeSymbol type)
    {
        return GetConversion(type) is not null ||
            type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Byte } ||
            Name(type) == Section;
    }

    private static bool IsPrimitiveScalar(ITypeSymbol type)
    {
        if (IsNullable(type)) type = ((INamedTypeSymbol)type).TypeArguments[0];
        return type.SpecialType is SpecialType.System_Boolean or SpecialType.System_Char or
            SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16 or
            SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64 or
            SpecialType.System_Single or SpecialType.System_Double;
    }

    private static string? GetConversion(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol named && named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            type = named.TypeArguments[0];
        }

        type = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);

        var typeName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        if (type.TypeKind == TypeKind.Enum)
        {
            return $"({typeName})new global::System.ComponentModel.EnumConverter(typeof({typeName})).ConvertFromInvariantString(value)!";
        }

        if (type.ToDisplayString() == "System.Uri")
        {
            return $"({typeName})new global::System.UriTypeConverter().ConvertFromInvariantString(value)!";
        }

        var converter = type.SpecialType switch
        {
            SpecialType.System_String => "StringConverter",
            SpecialType.System_Boolean => "BooleanConverter",
            SpecialType.System_Char => "CharConverter",
            SpecialType.System_Byte => "ByteConverter",
            SpecialType.System_SByte => "SByteConverter",
            SpecialType.System_Int16 => "Int16Converter",
            SpecialType.System_UInt16 => "UInt16Converter",
            SpecialType.System_Int32 => "Int32Converter",
            SpecialType.System_UInt32 => "UInt32Converter",
            SpecialType.System_Int64 => "Int64Converter",
            SpecialType.System_UInt64 => "UInt64Converter",
            SpecialType.System_Single => "SingleConverter",
            SpecialType.System_Double => "DoubleConverter",
            SpecialType.System_Decimal => "DecimalConverter",
            SpecialType.System_DateTime => "DateTimeConverter",
            _ => type.ToDisplayString() switch
            {
                "System.Guid" => "GuidConverter",
                "System.TimeSpan" => "TimeSpanConverter",
                "System.DateTimeOffset" => "DateTimeOffsetConverter",
                "System.DateOnly" => "DateOnlyConverter",
                "System.TimeOnly" => "TimeOnlyConverter",
                "System.Version" => "VersionConverter",
                "System.Half" => "HalfConverter",
                "System.Int128" => "Int128Converter",
                "System.UInt128" => "UInt128Converter",
                "System.Globalization.CultureInfo" => "CultureInfoConverter",
                _ => null,
            },
        };
        return converter is null ? null : $"({typeName})new global::System.ComponentModel.{converter}().ConvertFromInvariantString(value)!";
    }
}
