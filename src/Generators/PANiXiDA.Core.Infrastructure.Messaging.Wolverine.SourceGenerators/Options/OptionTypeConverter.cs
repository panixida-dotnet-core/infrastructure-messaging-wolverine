using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal static class OptionTypeConverter
{
    private const string ConverterAttribute = "System.ComponentModel.TypeConverterAttribute";
    private const string ConverterBaseType = "System.ComponentModel.TypeConverter";
    private const string TypeMetadataName = "System.Type";

    private const string InvalidConverterMessage = "TypeConverter for '{0}' must be an accessible concrete TypeConverter with a public parameterless or System.Type constructor";
    private const string ConstructTypedConverter = "new {0}(typeof({1}))";
    private const string ConstructConverter = "new {0}()";

    internal static string? GetConstruction(ITypeSymbol type, Compilation compilation, out string? error)
    {
        error = null;
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            type = nullable.TypeArguments[0];
        }

        var attribute = FindAttribute(type, compilation);
        if (attribute is null)
        {
            return null;
        }

        var argument = attribute.ConstructorArguments.FirstOrDefault().Value;
        if (argument is null or string { Length: 0 })
        {
            return null;
        }

        var converter = argument as INamedTypeSymbol;
        if (argument is string name)
        {
            converter = OptionConverterTypeName.Resolve(name, compilation);
        }

        if (converter is not null && !converter.IsAbstract &&
            !converter.IsUnboundGenericType &&
            !OptionTypeDiscovery.ContainsTypeParameter(converter) &&
            compilation.IsSymbolAccessibleWithin(converter, compilation.Assembly) &&
            IsConverter(converter, compilation))
        {
            var construction = Construct(converter, type, compilation);
            if (construction is not null)
            {
                return construction;
            }
        }

        error = string.Format(InvalidConverterMessage, type);
        return null;
    }

    private static AttributeData? FindAttribute(ITypeSymbol type, Compilation compilation)
    {
        var attributeType = compilation.GetTypeByMetadataName(ConverterAttribute);
        for (var current = type as INamedTypeSymbol; current is not null; current = current.BaseType)
        {
            var attribute = current.GetAttributes().FirstOrDefault(candidate =>
                SymbolEqualityComparer.Default.Equals(candidate.AttributeClass, attributeType));
            if (attribute is not null)
            {
                return attribute;
            }
        }

        return null;
    }

    private static bool IsConverter(INamedTypeSymbol type, Compilation compilation)
    {
        var converterType = compilation.GetTypeByMetadataName(ConverterBaseType);
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, converterType))
            {
                return true;
            }
        }

        return false;
    }

    private static string? Construct(INamedTypeSymbol converter, ITypeSymbol type, Compilation compilation)
    {
        var constructors = converter.InstanceConstructors.Where(candidate => candidate.DeclaredAccessibility == Accessibility.Public).ToArray();
        var typeSymbol = compilation.GetTypeByMetadataName(TypeMetadataName);
        var constructor = constructors.FirstOrDefault(candidate => candidate.Parameters.Length == 1 &&
            candidate.Parameters[0].RefKind == RefKind.None &&
            SymbolEqualityComparer.Default.Equals(candidate.Parameters[0].Type, typeSymbol));
        if (constructor is not null)
        {
            return string.Format(ConstructTypedConverter, converter.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
        }

        return constructors.Any(candidate => candidate.Parameters.Length == 0)
            ? string.Format(ConstructConverter, converter.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
            : null;
    }
}
