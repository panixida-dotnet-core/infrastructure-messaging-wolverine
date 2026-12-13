using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Analyzers.Validation;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Validation;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Analyzers.UnitTests.Validation;

public sealed class ValidatorRegistrationAnalyzerTests
{
    private const string TrustedPlatformAssemblies = "TRUSTED_PLATFORM_ASSEMBLIES";
    private const string DiagnosticCategory = "PWolverine";
    private const string FluentValidationFile = "FluentValidation.dll";
    private const string AdapterName = "Wolverine";
    private const string LegacyRegistrationPath = "PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Generators/ValidatorRegistrations.g.cs";
    private const string PeerHintName = "PeerValidators.g.cs";
    private const string MissingRegistrationId = "PWOLVERINE001";
    private const string PeerValidatorSource = "public sealed class PeerValidator : FluentValidation.AbstractValidator<string>;";

    [Theory(DisplayName = "Only unregistered concrete validators emitted by peer generators produce a diagnostic")]
    [InlineData("public static class Host;", PeerValidatorSource, true)]
    [InlineData("public static class Host;", "public class Container<T> { public sealed class Nested : FluentValidation.AbstractValidator<string>; }", false)]
    [InlineData("public static class Host;", "public class Container { public sealed class Nested : FluentValidation.AbstractValidator<string>; }", true)]
    [InlineData(PeerValidatorSource, "public static class Generated;", false)]
    [InlineData("public partial class PeerValidator;", "public partial class PeerValidator : FluentValidation.AbstractValidator<string>;", true)]
    [InlineData("public static class Host;", "public abstract class BaseValidator : FluentValidation.AbstractValidator<string>;", false)]
    [InlineData("public static class Host;", "public class GenericValidator<T> : FluentValidation.AbstractValidator<T>;", false)]
    public async Task AnalyzerShouldRejectUnregisteredPeerValidators(
        string source,
        string peerSource,
        bool missing)
    {
        var compilation = CreateCompilation(source, "Peer_" + Guid.NewGuid().ToString("N"));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            new ValidatorRegistrationGenerator().AsSourceGenerator(),
            new PeerValidatorGenerator(peerSource).AsSourceGenerator());

        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out _, TestContext.Current.CancellationToken);

        var diagnostics = await output.WithAnalyzers([new ValidatorRegistrationAnalyzer()])
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        diagnostics.Select(diagnostic => diagnostic.Id).ShouldBe(missing ? [MissingRegistrationId] : []);
        diagnostics.ShouldAllBe(diagnostic => diagnostic.Descriptor.Category == DiagnosticCategory);
        diagnostics.ShouldAllBe(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Theory(DisplayName = "The validator analyzer is inactive without generated registrations or the required contracts")]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task AnalyzerShouldIgnoreCompilationsWithoutRegistrations(
        bool includeAdapter,
        bool includeFluentValidation)
    {
        var compilation = CreateCompilation("public static class Host;", "WithoutRegistrations", includeAdapter);
        if (!includeFluentValidation)
        {
            compilation = compilation.RemoveReferences(compilation.References.Single(reference =>
                Path.GetFileName(reference.Display) == FluentValidationFile));
        }

        var diagnostics = await compilation.WithAnalyzers([new ValidatorRegistrationAnalyzer()])
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "A peer validator in a compiled reference does not produce a local diagnostic")]
    public async Task AnalyzerShouldAcceptReferencedPeerValidators()
    {
        var application = CreateCompilation("public static class Application;", "Application", includeAdapter: false);
        GeneratorDriver peer = CSharpGeneratorDriver.Create(new PeerValidatorGenerator(PeerValidatorSource));
        peer.RunGeneratorsAndUpdateCompilation(application, out var generated, out _, TestContext.Current.CancellationToken);
        using var image = new MemoryStream();
        generated.Emit(image, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
        var host = CreateCompilation("public static class Host;", "Host").AddReferences(MetadataReference.CreateFromImage(image.ToArray()));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ValidatorRegistrationGenerator());
        driver.RunGeneratorsAndUpdateCompilation(host, out var output, out _, TestContext.Current.CancellationToken);

        var diagnostics = await output.WithAnalyzers([new ValidatorRegistrationAnalyzer()])
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        diagnostics.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Registrations from the original generator are recognized by hint name and assembly identity")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnalyzerShouldRecognizeLegacyRegistrationTrees(bool sameAssembly)
    {
        var compilation = CreateCompilation(PeerValidatorSource, "Peer");
        var identity = sameAssembly ? compilation.Assembly.Identity.ToString() : "OtherAssembly";
        var registration = $$"""
            file static class GeneratedWolverineValidators
            {
                internal static void Initialize()
                {
                    global::PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Generation.ValidatorRegistry.Register(
                        typeof(GeneratedWolverineValidators).Assembly,
                        "{{identity}}",
                        "global::PeerValidator",
                        null);
                }
            }
            """;
        var tree = CSharpSyntaxTree.ParseText(registration,
            path: LegacyRegistrationPath,
            cancellationToken: TestContext.Current.CancellationToken);

        var diagnostics = await compilation.AddSyntaxTrees(tree).WithAnalyzers([new ValidatorRegistrationAnalyzer()])
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        diagnostics.Select(diagnostic => diagnostic.Id).ShouldBe(sameAssembly ? [] : [MissingRegistrationId]);
    }

    private static CSharpCompilation CreateCompilation(string source, string name, bool includeAdapter = true)
    {
        var paths = ((string)AppContext.GetData(TrustedPlatformAssemblies)!).Split(Path.PathSeparator)
            .Where(path => includeAdapter || !Path.GetFileName(path).Contains(AdapterName, StringComparison.Ordinal));
        return CSharpCompilation.Create(name,
            [CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken)],
            paths.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    private sealed class PeerValidatorGenerator(string source) : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            context.RegisterSourceOutput(context.CompilationProvider,
                (output, _) => output.AddSource(PeerHintName, source));
        }
    }
}
