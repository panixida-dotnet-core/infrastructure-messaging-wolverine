using System.Collections.Concurrent;
using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared.Symbols;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared.Validation;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Analyzers.Validation;

/// <summary>
/// Detects validators added after the registration generator inspected the compilation.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ValidatorRegistrationAnalyzer : DiagnosticAnalyzer
{
    private const string MissingRegistrationId = "PWOLVERINE001";
    private const string MissingRegistrationTitle = "Generated validator requires a referenced project";
    private const string MissingRegistrationMessage = "Validator '{0}' was added after validator discovery; " +
        "generate it in a referenced project so the host can register it";

    private const int AssemblyNameArgument = 1;
    private const int ValidatorNameArgument = 2;

    private static readonly DiagnosticDescriptor MissingRegistration = new(
        MissingRegistrationId,
        MissingRegistrationTitle,
        MissingRegistrationMessage,
        WolverineConventions.DiagnosticCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [MissingRegistration];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterCompilationStartAction(StartAnalysis);
    }

    private static void StartAnalysis(CompilationStartAnalysisContext context)
    {
        var validatorContract = context.Compilation.GetTypeByMetadataName(ValidatorRegistrationNames.ValidatorContract);
        var registry = context.Compilation.GetTypeByMetadataName(ValidatorRegistrationNames.Registry);
        if (validatorContract is null || registry is null ||
            !context.Compilation.SyntaxTrees.Any(IsRegistrationTree))
        {
            return;
        }

        var registered = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
        var assemblyName = context.Compilation.Assembly.Identity.ToString();
        context.RegisterSemanticModelAction(model => CollectRegistrations(model, registry, assemblyName, registered));
        context.RegisterCompilationEndAction(end => ReportMissingRegistrations(end, validatorContract, registered));
    }

    private static void CollectRegistrations(
        SemanticModelAnalysisContext context,
        INamedTypeSymbol registry,
        string assemblyName,
        ConcurrentDictionary<string, byte> registered)
    {
        var model = context.SemanticModel;
        if (!IsRegistrationTree(model.SyntaxTree))
        {
            return;
        }

        foreach (var call in model.SyntaxTree.GetRoot(context.CancellationToken)
                     .DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (model.GetSymbolInfo(call, context.CancellationToken).Symbol is not IMethodSymbol method ||
                method.Name != ValidatorRegistrationNames.RegisterMethod || !SymbolEqualityComparer.Default.Equals(method.ContainingType, registry))
            {
                continue;
            }

            var name = model.GetConstantValue(call.ArgumentList.Arguments[AssemblyNameArgument].Expression, context.CancellationToken);
            var validatorName = model.GetConstantValue(call.ArgumentList.Arguments[ValidatorNameArgument].Expression, context.CancellationToken);
            if (name.Value is string value && value == assemblyName && validatorName.Value is string typeName)
            {
                registered.TryAdd(typeName, 0);
            }
        }
    }

    private static void ReportMissingRegistrations(
        CompilationAnalysisContext context,
        INamedTypeSymbol validatorContract,
        ConcurrentDictionary<string, byte> registered)
    {
        foreach (var type in TypeDiscovery.EnumerateTypes(context.Compilation.Assembly.GlobalNamespace))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (type.IsAbstract || TypeDiscovery.HasTypeParameters(type) ||
                !type.AllInterfaces.Any(contract =>
                    SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, validatorContract)) ||
                registered.ContainsKey(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(MissingRegistration, type.Locations.FirstOrDefault(), type.Name));
        }
    }

    private static bool IsRegistrationTree(SyntaxTree tree)
    {
        return Path.GetFileName(tree.FilePath) == ValidatorRegistrationNames.HintName;
    }
}
