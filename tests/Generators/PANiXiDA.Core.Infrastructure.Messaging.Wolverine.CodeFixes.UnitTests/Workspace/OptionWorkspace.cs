using System.Collections.Immutable;
using System.Reflection;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.CodeFixes.Options;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.CodeFixes.UnitTests.Workspace;

internal sealed class OptionWorkspace(Project? snapshot = null) : FixAllContext.DiagnosticProvider, IDisposable
{
    internal const string OptionsFile = "Options.cs";
    private const string HostProject = "Host";
    private const string TrustedPlatformAssemblies = "TRUSTED_PLATFORM_ASSEMBLIES";
    private const string UnsupportedOptionId = "PWOLVERINE101";
    private const string OptionsImport = "using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options;\n";
    private const string Adapter = "PANiXiDA.Core.Infrastructure.Messaging.Wolverine.dll";
    private const string Kafka = "Confluent.Kafka.dll";
    private const string ExtensionsPrefix = "Microsoft.Extensions.";

    private static readonly ImmutableArray<MetadataReference> References =
    [
        .. ((string)AppContext.GetData(TrustedPlatformAssemblies)!).Split(Path.PathSeparator)
            .Where(path => Path.GetDirectoryName(path) == Path.GetDirectoryName(typeof(object).Assembly.Location) ||
                Path.GetFileName(path) is Adapter or Kafka ||
                Path.GetFileName(path).StartsWith(ExtensionsPrefix, StringComparison.Ordinal))
            .Select(path => MetadataReference.CreateFromFile(path))
    ];

    private readonly AdhocWorkspace _workspace = new();

    internal static CancellationToken Token => TestContext.Current.CancellationToken;
    internal Solution Current => _workspace.CurrentSolution;
    internal OptionAccessibilityCodeFixProvider Provider { get; } = new();

    internal Project AddProject(string name)
    {
        var project = _workspace.AddProject(name, LanguageNames.CSharp)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .AddMetadataReferences(References)
            .AddAnalyzerReference(new AnalyzerFileReference(typeof(OptionBindingGenerator).Assembly.Location, new GeneratorLoader()));
        _workspace.TryApplyChanges(project.Solution).ShouldBeTrue();
        return Current.GetProject(project.Id)!;
    }

    internal Document AddDocument(string code, string fileName = OptionsFile, Project? project = null)
    {
        project ??= AddProject(HostProject);
        return _workspace.AddDocument(project.Id, fileName, SourceText.From(OptionsImport + code));
    }

    internal async Task<List<CodeAction>> ActionsAsync(Document document)
    {
        var diagnostic = (await GetDocumentDiagnosticsAsync(document, Token)).ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe(UnsupportedOptionId);
        var actions = new List<CodeAction>();
        await Provider.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), Token));
        return actions;
    }

    internal static async Task<Solution> ApplyAsync(CodeAction action)
    {
        var changes = await action.GetOperationsAsync(Token);
        return changes.OfType<ApplyChangesOperation>().ShouldHaveSingleItem().ChangedSolution;
    }

    public override async Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken)
    {
        var tree = await document.GetSyntaxTreeAsync(cancellationToken);
        return (await GetAllDiagnosticsAsync(document.Project, cancellationToken)).Where(diagnostic => diagnostic.Location.SourceTree == tree);
    }

    public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken)
        => Task.FromResult(Enumerable.Empty<Diagnostic>());

    public override async Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken)
    {
        project = snapshot ?? project;
        var trees = await Task.WhenAll(project.Documents.Select(document => document.GetSyntaxTreeAsync(cancellationToken)));
        var compilation = CSharpCompilation.Create(project.AssemblyName, trees!, References, (CSharpCompilationOptions)project.CompilationOptions!);
        return CSharpGeneratorDriver.Create(new OptionBindingGenerator()).RunGenerators(compilation, cancellationToken)
            .GetRunResult().Diagnostics;
    }

    public void Dispose() => _workspace.Dispose();

    private sealed class GeneratorLoader : IAnalyzerAssemblyLoader
    {
        public void AddDependencyLocation(string fullPath) { }

        public Assembly LoadFromPath(string fullPath) => typeof(OptionBindingGenerator).Assembly;
    }
}
