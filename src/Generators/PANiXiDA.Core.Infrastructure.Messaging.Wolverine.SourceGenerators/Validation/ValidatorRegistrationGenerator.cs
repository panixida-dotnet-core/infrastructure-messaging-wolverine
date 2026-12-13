using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared.Symbols;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared.Validation;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Validation;

/// <summary>
/// Generates scoped FluentValidation registrations for the current and referenced assemblies.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class ValidatorRegistrationGenerator : IIncrementalGenerator
{
    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var source = context.CompilationProvider
            .Select(static (compilation, token) => Generate((CSharpCompilation)compilation, token))
            .WithComparer(StringComparer.Ordinal);

        context.RegisterSourceOutput(source, static (output, text) =>
        {
            if (text.Length > 0)
            {
                output.AddSource(ValidatorRegistrationNames.HintName, text);
            }
        });
    }

    private static string Generate(
        CSharpCompilation compilation,
        CancellationToken token)
    {
        compilation = compilation.WithOptions(
            compilation.Options.WithMetadataImportOptions(MetadataImportOptions.All));
        var validatorContract = compilation.GetTypeByMetadataName(ValidatorRegistrationNames.ValidatorContract);
        if (validatorContract is null || compilation.GetTypeByMetadataName(ValidatorRegistrationNames.Registry) is null)
        {
            return string.Empty;
        }

        var assemblies = compilation.SourceModule.ReferencedAssemblySymbols
            .Append(compilation.Assembly)
            .OrderBy(assembly => assembly.Identity.ToString(), StringComparer.Ordinal)
            .ToArray();
        var builder = new ValidatorRegistrationSourceBuilder(assemblies);
        foreach (var assembly in assemblies)
        {
            foreach (var type in TypeDiscovery.EnumerateTypes(assembly.GlobalNamespace))
            {
                token.ThrowIfCancellationRequested();
                if (type.IsAbstract || TypeDiscovery.HasTypeParameters(type))
                {
                    continue;
                }

                var contract = type.AllInterfaces.FirstOrDefault(candidate =>
                    SymbolEqualityComparer.Default.Equals(candidate.OriginalDefinition, validatorContract));
                if (contract is null)
                {
                    continue;
                }

                builder.Add(
                    type,
                    contract,
                    CanReference(compilation, type) &&
                    compilation.IsSymbolAccessibleWithin(contract, compilation.Assembly));
            }
        }

        return builder.Build();
    }

    private static bool CanReference(
        Compilation compilation,
        INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.IsFileLocal)
            {
                return false;
            }
        }

        return compilation.IsSymbolAccessibleWithin(type, compilation.Assembly);
    }
}
