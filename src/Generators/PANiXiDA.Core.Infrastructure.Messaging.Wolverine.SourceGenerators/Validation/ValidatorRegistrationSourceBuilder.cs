using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared.Validation;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Validation;

internal sealed class ValidatorRegistrationSourceBuilder
{
    private const string ValidatorsType = "GeneratedWolverineValidators";
    private const string RegisterAssembliesMethod = "RegisterAssemblies";
    private const string DependencyInjection = "global::Microsoft.Extensions.DependencyInjection.";
    private const string DescriptorExtensions = DependencyInjection + "Extensions.ServiceCollectionDescriptorExtensions";
    private const string ScopedDescriptor = DependencyInjection + "ServiceDescriptor.Scoped";
    private const string TypeOfPrefix = "typeof(";

    private readonly StringBuilder source = new($$"""
        #nullable enable
        #pragma warning disable CA2255

        {{GeneratedSource.Attribute}}
        [global::System.Obsolete("Generated code may reference obsolete validators.")]
        file static class {{ValidatorsType}}
        {
            [global::System.Runtime.CompilerServices.ModuleInitializer]
            internal static void Initialize()
            {
                var assembly = typeof({{ValidatorsType}}).Assembly;
                global::{{ValidatorRegistrationNames.Registry}}.{{RegisterAssembliesMethod}}(
                    assembly,

        """);

    internal ValidatorRegistrationSourceBuilder(IAssemblySymbol[] assemblies)
    {
        for (var index = 0; index < assemblies.Length; index++)
        {
            source.Append(' ', 12)
                .Append(Literal(assemblies[index].Identity.ToString()))
                .Append(index == assemblies.Length - 1 ? ");\n" : ",\n");
        }
    }

    internal void Add(
        INamedTypeSymbol type,
        INamedTypeSymbol contract,
        bool accessible)
    {
        var typeName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        source.Append("        global::").Append(ValidatorRegistrationNames.Registry)
            .Append('.').Append(ValidatorRegistrationNames.RegisterMethod).Append("(\n")
            .Append("            assembly,\n")
            .Append(' ', 12)
            .Append(Literal(type.ContainingAssembly.Identity.ToString()))
            .Append(",\n")
            .Append(' ', 12)
            .Append(Literal(typeName))
            .Append(",\n");

        if (!accessible)
        {
            source.Append("            null);\n");
            return;
        }

        source.Append("            static services =>\n            {\n")
            .Append(' ', 16).Append(DescriptorExtensions).Append(".TryAddEnumerable(\n")
            .Append("                    services,\n")
            .Append(' ', 20).Append(ScopedDescriptor).Append("(\n")
            .Append(' ', 24)
            .Append(TypeOfPrefix)
            .Append(contract.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
            .Append("),\n")
            .Append(' ', 24)
            .Append(TypeOfPrefix)
            .Append(typeName)
            .Append(")));\n")
            .Append(' ', 16).Append(DescriptorExtensions).Append(".TryAdd(\n")
            .Append("                    services,\n")
            .Append(' ', 20).Append(ScopedDescriptor).Append("(\n")
            .Append(' ', 24)
            .Append(TypeOfPrefix)
            .Append(typeName)
            .Append("),\n")
            .Append(' ', 24)
            .Append(TypeOfPrefix)
            .Append(typeName)
            .Append(")));\n")
            .Append("            });\n");
    }

    internal string Build()
    {
        return source.Append("    }\n}\n").ToString();
    }

    private static string Literal(string value)
    {
        return SymbolDisplay.FormatLiteral(value, quote: true);
    }
}
