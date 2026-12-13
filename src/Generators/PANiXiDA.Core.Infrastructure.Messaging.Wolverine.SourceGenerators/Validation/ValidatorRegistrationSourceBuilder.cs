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
    private const string AssemblyIndent = "            ";
    private const string AssemblySeparator = ",\n";
    private const string EndInvocation = ");\n";
    private const string InaccessibleValidator = "            null);\n";
    private const string Header = $$"""
        #nullable enable
        {{GeneratedSource.DisableInitializerWarning}}

        {{GeneratedSource.Attribute}}
        [global::System.Obsolete("Generated code may reference obsolete validators.")]
        file static class {{ValidatorsType}}
        {
        {{GeneratedSource.ModuleInitializer}}
                var assembly = typeof({{ValidatorsType}}).Assembly;
                global::{{ValidatorRegistrationNames.Registry}}.{{RegisterAssembliesMethod}}(
                    assembly,

        """;

    private const string Registration = $$"""
                global::{{ValidatorRegistrationNames.Registry}}.{{ValidatorRegistrationNames.RegisterMethod}}(
                    assembly,
                    {0},
                    {1},

        """;

    private const string ServiceFactory = """
                    static services =>
                    {

        """;
    private const string ServiceFactoryEnd = "            });\n";
    private const string AddEnumerable = DescriptorExtensions + ".TryAddEnumerable";
    private const string AddService = DescriptorExtensions + ".TryAdd";
    private const string ScopedRegistration = $$"""
                        {0}(
                            services,
                            {{ScopedDescriptor}}(
                                {1},
                                {2}));

        """;

    private readonly StringBuilder source = new(Header);

    internal ValidatorRegistrationSourceBuilder(IAssemblySymbol[] assemblies)
    {
        for (var index = 0; index < assemblies.Length; index++)
        {
            source.Append(AssemblyIndent)
                .Append(Literal(assemblies[index].Identity.ToString()))
                .Append(index == assemblies.Length - 1 ? EndInvocation : AssemblySeparator);
        }
    }

    internal void Add(
        INamedTypeSymbol type,
        INamedTypeSymbol contract,
        bool accessible)
    {
        var typeName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        source.AppendFormat(Registration, Literal(type.ContainingAssembly.Identity.ToString()), Literal(typeName));
        if (!accessible)
        {
            source.Append(InaccessibleValidator);
            return;
        }

        var interfaceType = GeneratedSource.TypeOf(contract.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
        var implementationType = GeneratedSource.TypeOf(typeName);
        source.Append(ServiceFactory)
            .AppendFormat(ScopedRegistration, AddEnumerable, interfaceType, implementationType)
            .AppendFormat(ScopedRegistration, AddService, implementationType, implementationType)
            .Append(ServiceFactoryEnd);
    }

    internal string Build()
    {
        return source.Append(GeneratedSource.EndMethod).Append(GeneratedSource.EndType).ToString();
    }

    private static string Literal(string value)
    {
        return SymbolDisplay.FormatLiteral(value, quote: true);
    }
}
