using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Behaviors;

/// <summary>
/// Generates the type and constructor metadata used by Wolverine request behavior policies.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed partial class RequestBehaviorMetadataGenerator : IIncrementalGenerator
{
    private const string ApplicationAssembly = "PANiXiDA.Core.Application";
    private const string DomainAssembly = "PANiXiDA.Core.Domain";
    private const string HintName = "RequestBehaviorMetadata.g.cs";
    private const string RequestContract = ApplicationAssembly + ".Messaging.Mediator.Contracts.IRequest`1";
    private const string MessageContract = DomainAssembly + ".Abstractions.IMessage";
    private const string ContractNamespace = ApplicationAssembly + ".Messaging.Behaviors.Abstractions.";
    private const string ResultName = "PANiXiDA.Core.ResultPattern.Result";
    private const string BeforeContract = ContractNamespace + "IBeforeMessageBehavior`1";
    private const string AfterContract = ContractNamespace + "IAfterMessageBehavior`2";
    private const string FinallyContract = ContractNamespace + "IFinallyMessageBehavior`2";
    private const string RegisterMessageMethod = "RegisterMessage";

    private static readonly string[] ContractNames = [BeforeContract, AfterContract, FinallyContract];

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var referencedTypes = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is TypeOfExpressionSyntax or GenericNameSyntax,
            static (syntaxContext, token) => GetReferencedTypes(syntaxContext, token)).Collect();
        var source = context.CompilationProvider.Combine(referencedTypes)
            .Select(static (input, token) => Generate((CSharpCompilation)input.Left, input.Right, token))
            .WithComparer(StringComparer.Ordinal);

        context.RegisterSourceOutput(source, static (output, text) =>
        {
            if (text.Length > 0)
            {
                output.AddSource(HintName, text);
            }
        });
    }

    private static ImmutableArray<INamedTypeSymbol> GetReferencedTypes(
        GeneratorSyntaxContext context,
        CancellationToken token)
    {
        if (context.Node is TypeOfExpressionSyntax typeOf)
        {
            return context.SemanticModel.GetTypeInfo(typeOf.Type, token).Type is INamedTypeSymbol type
                ? [type] : [];
        }

        return context.SemanticModel.GetSymbolInfo(context.Node, token).Symbol switch
        {
            INamedTypeSymbol type => [type],
            IMethodSymbol method => [.. method.TypeArguments.OfType<INamedTypeSymbol>()],
            _ => []
        };
    }

    private static string Generate(
        CSharpCompilation compilation,
        ImmutableArray<ImmutableArray<INamedTypeSymbol>> referencedTypes,
        CancellationToken token)
    {
        if (compilation.GetTypeByMetadataName(RequestBehaviorMetadataNames.Registry) is null)
        {
            return string.Empty;
        }

        var contracts = ContractNames
            .Select(compilation.GetTypeByMetadataName)
            .OfType<INamedTypeSymbol>()
            .ToArray();
        var requestContract = compilation.GetTypeByMetadataName(RequestContract);
        var messageContract = compilation.GetTypeByMetadataName(MessageContract);
        var resultBase = compilation.GetTypeByMetadataName(ResultName);
        if (contracts.Length != ContractNames.Length || requestContract is null || messageContract is null || resultBase is null)
        {
            return string.Empty;
        }

        var assemblies = compilation.SourceModule.ReferencedAssemblySymbols
            .Where(assembly => IsMessagingAssembly(assembly) ||
                assembly.Modules.Any(module => module.ReferencedAssemblySymbols.Any(IsMessagingAssembly)))
            .Concat([compilation.Assembly])
            .ToArray();
        var types = DiscoverTypes(compilation, assemblies, token);
        var explicitlyReferenced = AddReferencedTypes(compilation, types, assemblies, referencedTypes);
        var behaviors = types
            .Where(type => type.AllInterfaces.Any(contract => IsContract(contract, contracts)) ||
                explicitlyReferenced.Contains(type))
            .OrderBy(TypeName, StringComparer.Ordinal)
            .ToArray();
        var pairs = FindRequestPairs(compilation, types, requestContract, messageContract, resultBase);
        var registrations = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var message in pairs.Select(pair => pair.Request).Where(message => CanReference(compilation, message)))
        {
            var isRequest = message.AllInterfaces.Any(contract =>
                SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, requestContract));
            var requestFlag = isRequest ? GeneratedSource.TrueLiteral : GeneratedSource.FalseLiteral;
            registrations.Add(RequestBehaviorMetadataSourceBuilder.Call(RegisterMessageMethod, TypeOf(message), requestFlag));
        }

        foreach (var behavior in behaviors)
        {
            AddBehavior(registrations, behavior, contracts);
        }

        AddBindings(compilation, registrations, behaviors, contracts, pairs, types, token);
        return RequestBehaviorMetadataSourceBuilder.Build(registrations);
    }

    private static bool IsMessagingAssembly(IAssemblySymbol assembly)
        => assembly.Name is ApplicationAssembly or DomainAssembly or WolverineConventions.AdapterAssembly;

    private static bool IsContract(
        INamedTypeSymbol type,
        INamedTypeSymbol[] contracts)
    {
        return contracts.Any(contract => SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, contract));
    }

    private static bool IsAssignable(
        CSharpCompilation compilation,
        ITypeSymbol source,
        ITypeSymbol destination)
    {
        var conversion = compilation.ClassifyConversion(source, destination);
        return conversion.IsIdentity || conversion.IsImplicit && (conversion.IsReference || conversion.IsBoxing);
    }

    private static bool CanReference(
        Compilation compilation,
        INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.IsFileLocal || current.ContainingType is { IsGenericType: true })
            {
                return false;
            }
        }

        return compilation.IsSymbolAccessibleWithin(type, compilation.Assembly) && type.TypeKind != TypeKind.Error;
    }

    private static bool HasTypeParameter(ITypeSymbol type)
    {
        return type is ITypeParameterSymbol ||
            type is IArrayTypeSymbol array && HasTypeParameter(array.ElementType) ||
            type is INamedTypeSymbol named &&
            (named.TypeArguments.Any(HasTypeParameter) ||
                named.ContainingType is not null && HasTypeParameter(named.ContainingType));
    }

    private static string TypeOf(ITypeSymbol type) => GeneratedSource.TypeOf(TypeName(type));

    private static string TypeName(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol named && named.IsGenericType && HasTypeParameter(named))
        {
            type = named.OriginalDefinition.ConstructUnboundGenericType();
        }

        return type.ToDisplayString(
            SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
                SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers));
    }
}
