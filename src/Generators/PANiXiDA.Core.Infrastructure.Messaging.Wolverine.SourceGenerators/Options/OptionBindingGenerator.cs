using Microsoft.CodeAnalysis;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared.Symbols;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

/// <summary>
/// Generates reflection-free configuration binders for Wolverine options and their derived types.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class OptionBindingGenerator : IIncrementalGenerator
{
    private const string UnsupportedOptionId = "PWOLVERINE101";
    private const string UnsupportedOptionTitle = "Options cannot be bound by the source generator";
    private const string UnsupportedOptionMessage = "Options '{0}' cannot be bound without reflection: {1}";
    private const string InaccessibleType = "the type must be accessible to generated code";
    private const string KeyNameAttribute = "Microsoft.Extensions.Configuration.ConfigurationKeyNameAttribute";
    private const string AssemblyMetadataAttribute = "System.Reflection.AssemblyMetadataAttribute";

    private const string HintName = "OptionBindings.g.cs";
    private const string OptionsNamespace = "PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.";

    private static readonly string[] OptionTypeNames = ["KafkaBrokerOption", "KafkaProducerOption", "KafkaConsumerOption", "RecurringCommandOption"];

    private static readonly DiagnosticDescriptor UnsupportedOption = new(
        UnsupportedOptionId,
        UnsupportedOptionTitle,
        UnsupportedOptionMessage,
        WolverineConventions.DiagnosticCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterSourceOutput(context.CompilationProvider, Generate);
    }

    private static void Generate(SourceProductionContext context, Compilation compilation)
    {
        if (compilation.GetTypeByMetadataName(OptionBindingNames.Registry) is null)
        {
            return;
        }

        var optionTypes = OptionTypeNames
            .Select(name => compilation.GetTypeByMetadataName(OptionsNamespace + name))
            .Where(type => type is not null).ToArray();
        var keyNameAttribute = compilation.GetTypeByMetadataName(KeyNameAttribute);
        var metadataAttribute = compilation.GetTypeByMetadataName(AssemblyMetadataAttribute);
        var templates = new GenericOptionTemplates(compilation, metadataAttribute, type => IsOption(type, optionTypes));
        var discovery = new OptionTypeDiscovery(compilation, templates, collectTemplates: false, context.CancellationToken);
        var initialization = new OptionBindingInitialization();
        var optionIndex = 0;
        var candidates = GetCandidates(compilation, discovery.Discover())
            .Where(type => IsOption(type, optionTypes) && !HasGeneratedBinder(type, metadataAttribute))
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
            .OrderBy(type => type.ToDisplayString(), StringComparer.Ordinal).ToArray();
        foreach (var type in candidates)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (type.IsFileLocal || !compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))
            {
                if (SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly))
                {
                    context.ReportDiagnostic(Diagnostic.Create(UnsupportedOption, type.Locations.FirstOrDefault(),
                        type.Name, InaccessibleType));
                }

                continue;
            }

            var builder = new OptionBindingSourceBuilder(compilation, keyNameAttribute, optionIndex++);
            var method = builder.Build(type);
            var bindingSource = builder.Complete();
            if (builder.Error is not null)
            {
                context.ReportDiagnostic(Diagnostic.Create(UnsupportedOption,
                    type.Locations.FirstOrDefault(location => location.IsInSource), type.Name, builder.Error));
                continue;
            }

            initialization.Add(type, method, bindingSource, SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly));
        }

        if (discovery.HasOptionTemplates)
        {
            initialization.AddTemplates(templates, context.CancellationToken);
        }

        context.AddSource(HintName, initialization.Build());
    }

    private static bool HasGeneratedBinder(INamedTypeSymbol type, INamedTypeSymbol? metadataAttribute)
    {
        return type.ContainingAssembly.GetAttributes().Any(attribute =>
            SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, metadataAttribute) &&
            attribute.ConstructorArguments.Length == 2 &&
            attribute.ConstructorArguments[0].Value as string == OptionBindingNames.GeneratedBinderKey &&
            attribute.ConstructorArguments[1].Value as string == type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
    }

    private static IEnumerable<INamedTypeSymbol> GetCandidates(Compilation compilation, IEnumerable<INamedTypeSymbol> discovered)
    {
        var declaredTypes = compilation.SourceModule.ReferencedAssemblySymbols.Append(compilation.Assembly)
            .SelectMany(assembly => TypeDiscovery.EnumerateTypes(assembly.GlobalNamespace))
            .Where(type => !type.IsAbstract && !TypeDiscovery.HasTypeParameters(type));
        return declaredTypes.Concat(discovered);
    }

    private static bool IsOption(INamedTypeSymbol type, INamedTypeSymbol?[] optionTypes)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (optionTypes.Any(option => SymbolEqualityComparer.Default.Equals(current, option)))
            {
                return true;
            }
        }

        return false;
    }
}
