using System.ComponentModel;
using System.Text;

using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionBindingSourceBuilder
{
    private const string ConverterMethodPrefix = "CreateConverter";
    private const string GetConverterMethod = OptionBindingNames.QualifiedRegistry + ".GetConverter";

    private const string UriTypeName = "System.Uri";
    private const string GuidTypeName = "System.Guid";
    private const string TimeSpanTypeName = "System.TimeSpan";
    private const string DateTimeOffsetTypeName = "System.DateTimeOffset";
    private const string DateOnlyTypeName = "System.DateOnly";
    private const string TimeOnlyTypeName = "System.TimeOnly";
    private const string VersionTypeName = "System.Version";
    private const string HalfTypeName = "System.Half";
    private const string Int128TypeName = "System.Int128";
    private const string UInt128TypeName = "System.UInt128";
    private const string CultureInfoTypeName = "System.Globalization.CultureInfo";

    private const string DateOnlyConverterName = "DateOnlyConverter";
    private const string TimeOnlyConverterName = "TimeOnlyConverter";
    private const string VersionConverterName = "VersionConverter";
    private const string HalfConverterName = "HalfConverter";
    private const string Int128ConverterName = "Int128Converter";
    private const string UInt128ConverterName = "UInt128Converter";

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

        return CanConvertScalar(type) ? GeneratedSource.TrueLiteral : GeneratedSource.FalseLiteral;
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
            method = $"{ConverterMethodPrefix}{optionIndex}_{converterMethods.Count}";
            converterMethods.Add(converter, method);
            source.Append($"    private static global::System.ComponentModel.TypeConverter {method}()\n    {{\n");
            AppendInvocation(source, $"return {converter};");
            source.Append(EndMethod);
        }

        var convertedType = IsNullable(type) ? ((INamedTypeSymbol)type).TypeArguments[0] : type;
        return $"{GetConverterMethod}<{Name(convertedType)}>(static () => {method}())";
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

        if (type.ToDisplayString() == UriTypeName)
        {
            return $"({typeName})new global::System.UriTypeConverter().ConvertFromInvariantString(value)!";
        }

        var converter = type.SpecialType switch
        {
            SpecialType.System_String => nameof(StringConverter),
            SpecialType.System_Boolean => nameof(BooleanConverter),
            SpecialType.System_Char => nameof(CharConverter),
            SpecialType.System_Byte => nameof(ByteConverter),
            SpecialType.System_SByte => nameof(SByteConverter),
            SpecialType.System_Int16 => nameof(Int16Converter),
            SpecialType.System_UInt16 => nameof(UInt16Converter),
            SpecialType.System_Int32 => nameof(Int32Converter),
            SpecialType.System_UInt32 => nameof(UInt32Converter),
            SpecialType.System_Int64 => nameof(Int64Converter),
            SpecialType.System_UInt64 => nameof(UInt64Converter),
            SpecialType.System_Single => nameof(SingleConverter),
            SpecialType.System_Double => nameof(DoubleConverter),
            SpecialType.System_Decimal => nameof(DecimalConverter),
            SpecialType.System_DateTime => nameof(DateTimeConverter),
            _ => type.ToDisplayString() switch
            {
                GuidTypeName => nameof(GuidConverter),
                TimeSpanTypeName => nameof(TimeSpanConverter),
                DateTimeOffsetTypeName => nameof(DateTimeOffsetConverter),
                DateOnlyTypeName => DateOnlyConverterName,
                TimeOnlyTypeName => TimeOnlyConverterName,
                VersionTypeName => VersionConverterName,
                HalfTypeName => HalfConverterName,
                Int128TypeName => Int128ConverterName,
                UInt128TypeName => UInt128ConverterName,
                CultureInfoTypeName => nameof(CultureInfoConverter),
                _ => null,
            },
        };
        return converter is null ? null : $"({typeName})new global::System.ComponentModel.{converter}().ConvertFromInvariantString(value)!";
    }
}
