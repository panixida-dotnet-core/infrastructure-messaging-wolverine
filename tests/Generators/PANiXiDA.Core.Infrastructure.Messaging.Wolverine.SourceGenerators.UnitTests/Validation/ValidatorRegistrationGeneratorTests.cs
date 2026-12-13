using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

using FluentValidation;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.DependencyInjection;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Validation;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Generation;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Validation;

public sealed class ValidatorRegistrationGeneratorTests
{
    private const string ApplicationPrefix = "Application_";
    private const string HostPrefix = "Host_";
    private const string StablePrefix = "Stable_";
    private const string ValidatorsPrefix = "Validators_";
    private const string MissingDependencyAssembly = "WithoutFluentValidation";
    private const string HostSource = "public static class Host;";
    private const string FluentValidationFile = "FluentValidation.dll";
    private const string AdapterName = "Wolverine";
    private const string PeerHintName = "PeerValidators.g.cs";
    private const string AssemblyIdentityMismatchId = "CS1701";
    private const string AssemblyVersionMismatchId = "CS1702";
    private const string PeerValidatorSource = "public sealed class PeerValidator : FluentValidation.AbstractValidator<string>;";

    internal const string Source = """
        using FluentValidation;
        public sealed class Dependency;
        public abstract class BaseValidator<T> : AbstractValidator<T>;
        public sealed class AlphaValidator(Dependency dependency) : BaseValidator<string>
        {
            public Dependency Dependency { get; } = dependency;
        }
        public sealed class BetaValidator : AbstractValidator<string>
        {
            public BetaValidator() { RuleFor(value => value).NotEmpty(); }
        }
        internal sealed class InternalValidator : AbstractValidator<int>;
        public class GenericValidator<T> : AbstractValidator<T>;
        public class GenericContainer<T> { public sealed class NestedValidator : AbstractValidator<string>; }
        public static class Container { public sealed class NestedValidator : AbstractValidator<long>; }
        """;

    [Fact(DisplayName = "A host registers validators from a referenced assembly without a Wolverine dependency")]
    public void GeneratorShouldRegisterReferencedApplicationValidators()
    {
        var application = Compile(
            "using FluentValidation; public sealed class Validator : AbstractValidator<string>;",
            generate: false,
            includeAdapter: false);
        var host = Compile(HostSource, references: [application.Reference]);
        RuntimeHelpers.RunModuleConstructor(host.Assembly.ManifestModule.ModuleHandle);
        var services = new ServiceCollection();

        ValidatorRegistry.AddValidators(services, [host.Assembly]);
        services.ShouldBeEmpty();
        ValidatorRegistry.AddValidators(services, [application.Assembly]);

        services.Count.ShouldBe(2);
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IValidator<string>>().GetType().Assembly.ShouldBe(application.Assembly);
        application.Assembly.GetReferencedAssemblies().ShouldNotContain(reference =>
            reference.Name!.Contains(AdapterName, StringComparison.Ordinal));
    }

    [Fact(DisplayName = "Referenced internal validators are supplied by their declaring module generator")]
    public void GeneratorShouldMergeDeclaringAndHostRegistrations()
    {
        var application = Compile(Source);
        var host = Compile(HostSource, references: [application.Reference]);
        RuntimeHelpers.RunModuleConstructor(host.Assembly.ManifestModule.ModuleHandle);
        var services = new ServiceCollection();

        ValidatorRegistry.AddValidators(services, [application.Assembly]);

        services.Count.ShouldBe(8);
        services.ShouldContain(descriptor => descriptor.ServiceType == typeof(IValidator<int>));
    }

    [Fact(DisplayName = "A rebuilt host discovers validators added to a same-version application assembly")]
    public void GeneratorShouldDiscoverValidatorsAfterHostRebuild()
    {
        var original = Compile(PeerValidatorSource, generate: false, includeAdapter: false);
        var replacementCompilation = CreateCompilation(
            PeerValidatorSource + " public sealed class AddedValidator : FluentValidation.AbstractValidator<int>;",
            original.Assembly.GetName().Name!,
            includeAdapter: false);
        using var replacementImage = new MemoryStream();
        using var referenceImage = new MemoryStream();
        replacementCompilation.Emit(
                replacementImage,
                metadataPEStream: referenceImage,
                options: new Microsoft.CodeAnalysis.Emit.EmitOptions(includePrivateMembers: false),
                cancellationToken: TestContext.Current.CancellationToken)
            .Success.ShouldBeTrue();
        var reference = MetadataReference.CreateFromImage(referenceImage.ToArray());
        var host = Compile(HostSource, references: [reference]);
        var context = new AssemblyLoadContext("RebuiltApplication", isCollectible: true);
        replacementImage.Position = 0;
        var replacement = context.LoadFromStream(replacementImage);
        using var hostImage = new MemoryStream(host.Image);
        var hostAssembly = context.LoadFromStream(hostImage);
        var services = new ServiceCollection();

        try
        {
            replacement.FullName.ShouldBe(original.Assembly.FullName);
            RuntimeHelpers.RunModuleConstructor(hostAssembly.ManifestModule.ModuleHandle);
            ValidatorRegistry.AddValidators(services, [replacement]);

            services.Count.ShouldBe(4);
            services.ShouldContain(descriptor => descriptor.ServiceType == typeof(IValidator<int>));
            using var provider = services.BuildServiceProvider();
            provider.GetRequiredService<IValidator<string>>().GetType().Assembly.ShouldBe(replacement);
            provider.GetRequiredService<IValidator<int>>().GetType().Assembly.ShouldBe(replacement);
        }
        finally
        {
            context.Unload();
        }
    }

    [Theory(DisplayName = "Validator registrations belong to the selected assembly load context")]
    [InlineData(true)]
    [InlineData(false)]
    public void GeneratorShouldIsolateAssemblyLoadContexts(bool generateInDeclaringAssembly)
    {
        var module = Compile(PeerValidatorSource, generate: generateInDeclaringAssembly);
        var host = Compile(HostSource, references: [module.Reference]);
        var firstContext = new AssemblyLoadContext("First", isCollectible: true);
        var secondContext = new AssemblyLoadContext("Second", isCollectible: true);
        using var firstImage = new MemoryStream(module.Image);
        using var secondImage = new MemoryStream(module.Image);
        var firstAssembly = firstContext.LoadFromStream(firstImage);
        var secondAssembly = secondContext.LoadFromStream(secondImage);
        using var firstHostImage = new MemoryStream(host.Image);
        using var secondHostImage = new MemoryStream(host.Image);
        var firstHost = firstContext.LoadFromStream(firstHostImage);
        var secondHost = secondContext.LoadFromStream(secondHostImage);
        var first = new ServiceCollection();
        var second = new ServiceCollection();

        try
        {
            RuntimeHelpers.RunModuleConstructor(firstHost.ManifestModule.ModuleHandle);
            RuntimeHelpers.RunModuleConstructor(secondHost.ManifestModule.ModuleHandle);
            ValidatorRegistry.AddValidators(first, [firstAssembly]);
            ValidatorRegistry.AddValidators(second, [secondAssembly]);

            first.Count.ShouldBe(2);
            second.Count.ShouldBe(2);
            first.ShouldAllBe(descriptor => descriptor.ImplementationType!.Assembly == firstAssembly);
            second.ShouldAllBe(descriptor => descriptor.ImplementationType!.Assembly == secondAssembly);
        }
        finally
        {
            firstContext.Unload();
            secondContext.Unload();
        }
    }

    [Theory(DisplayName = "Validator registrations do not prevent their assembly load context from unloading")]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratorShouldAllowAssemblyLoadContextUnloading(bool referenced)
    {
        var module = Compile(PeerValidatorSource, generate: !referenced);
        var host = referenced ? Compile(HostSource, references: [module.Reference]) : module;
        var context = RegisterAndUnload(host.Image, referenced ? module.Assembly : null);

        for (var attempt = 0; attempt < 10 && context.IsAlive; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        context.IsAlive.ShouldBeFalse();
    }

    [Theory(DisplayName = "An unrelated host with an unresolvable reference does not prevent validator registration")]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratorShouldIgnoreUnresolvableHostReferences(bool invalidFile)
    {
        var module = Compile(PeerValidatorSource);
        var host = Compile(HostSource, references: [module.Reference]);
        var context = new RejectingReferenceLoadContext(module.Assembly.GetName().Name!, invalidFile);
        using var image = new MemoryStream(host.Image);
        var hostAssembly = context.LoadFromStream(image);
        RuntimeHelpers.RunModuleConstructor(hostAssembly.ManifestModule.ModuleHandle);
        var services = new ServiceCollection();

        try
        {
            ValidatorRegistry.AddValidators(services, [module.Assembly]);

            context.Attempts.ShouldBeGreaterThan(0);
            services.Count.ShouldBe(2);
            services.ShouldAllBe(descriptor => descriptor.ImplementationType!.Assembly == module.Assembly);
        }
        finally
        {
            context.Unload();
        }
    }

    [Theory(DisplayName = "Inaccessible validators fail explicitly when their assembly is selected")]
    [InlineData("internal sealed class HiddenValidator : AbstractValidator<string>;", true)]
    [InlineData("public static class Container { private sealed class HiddenValidator : AbstractValidator<string>; }", false)]
    [InlineData("file sealed class HiddenValidator : AbstractValidator<string>;", false)]
    public void GeneratorShouldRejectInaccessibleValidators(
        string declaration,
        bool referenced)
    {
        var application = Compile("using FluentValidation; " + declaration, generate: !referenced);
        if (referenced)
        {
            var host = Compile(HostSource, references: [application.Reference]);
            RuntimeHelpers.RunModuleConstructor(host.Assembly.ManifestModule.ModuleHandle);
            ValidatorRegistry.AddValidators(new ServiceCollection(), [host.Assembly]);
        }

        var exception = Should.Throw<InvalidOperationException>(() =>
            ValidatorRegistry.AddValidators(new ServiceCollection(), [application.Assembly]));

        exception.Message.ShouldContain("No generated validator registration exists");
        exception.Message.ShouldContain("HiddenValidator");
    }

    [Fact(DisplayName = "Empty assemblies are valid while missing generator metadata fails explicitly")]
    public void GeneratorShouldDistinguishEmptyAndMissingMetadata()
    {
        var empty = Compile("public static class Empty;");
        var missing = Compile("public static class Missing;", generate: false);
        var services = new ServiceCollection();

        ValidatorRegistry.AddValidators(services, [empty.Assembly]);
        var exception = Should.Throw<InvalidOperationException>(() =>
            ValidatorRegistry.AddValidators(services, [missing.Assembly]));

        services.ShouldBeEmpty();
        exception.Message.ShouldContain("No generated validator metadata exists");
    }

    [Fact(DisplayName = "A host registers peer-generated validators from a compiled Application assembly")]
    public void GeneratorShouldRegisterReferencedPeerValidators()
    {
        var compilation = CreateCompilation(
            "public static class Application;",
            ApplicationPrefix + Guid.NewGuid().ToString(TestMetadataNames.CompactGuidFormat),
            includeAdapter: false);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new PeerValidatorGenerator(PeerValidatorSource));
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var applicationCompilation, out _, TestContext.Current.CancellationToken);
        var application = Emit(applicationCompilation, string.Empty);
        var hostCompilation = CreateCompilation(
            HostSource,
            HostPrefix + Guid.NewGuid().ToString(TestMetadataNames.CompactGuidFormat),
            references: [application.Reference]);
        var result = Generate(hostCompilation);
        var host = Emit(result.Compilation, result.Source);
        RuntimeHelpers.RunModuleConstructor(host.Assembly.ManifestModule.ModuleHandle);
        var services = new ServiceCollection();

        ValidatorRegistry.AddValidators(services, [application.Assembly]);

        services.Count.ShouldBe(2);
        services.ShouldAllBe(descriptor => descriptor.ImplementationType!.Assembly == application.Assembly);
    }

    [Fact(DisplayName = "Validator generation uses semantic contract matching and a file-local implementation")]
    public void GeneratorShouldIgnoreLookalikeContracts()
    {
        var module = Compile("""
            namespace Other { public interface IValidator<T>; }
            public sealed class LookalikeValidator : Other.IValidator<string>;
            public static class GeneratedWolverineValidators;
            """);
        var services = new ServiceCollection();

        ValidatorRegistry.AddValidators(services, [module.Assembly]);

        services.ShouldBeEmpty();
        module.Generated.ShouldContain("file static class GeneratedWolverineValidators");
        module.Generated.ShouldNotContain("LookalikeValidator");
    }

    [Fact(DisplayName = "Validator generation is disabled when the adapter contract is absent")]
    public void GeneratorShouldRequireAdapterContract()
    {
        var module = Compile("using FluentValidation; public sealed class Validator : AbstractValidator<string>;", includeAdapter: false);

        module.Generated.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Validator registration output is stable when rule bodies change")]
    public void GeneratorShouldKeepOutputStableForRuleChanges()
    {
        var name = StablePrefix + Guid.NewGuid().ToString(TestMetadataNames.CompactGuidFormat);
        var original = Generate(CreateCompilation(Source, name));
        var changed = Generate(CreateCompilation(Source.Replace(".NotEmpty()", ".MinimumLength(3)"), name));

        changed.Source.ShouldBe(original.Source);
    }

    [Theory(DisplayName = "Obsolete validators do not break compilation of a host")]
    [InlineData("[System.Obsolete(\"Removed\", true)]")]
    [InlineData("[System.Obsolete(\"Deprecated\")]")]
    [InlineData("[System.Obsolete]")]
    [InlineData("[System.Obsolete(\"Deprecated\", DiagnosticId = \"OLD001\")]")]
    public void GeneratorShouldHandleObsoleteValidators(string attribute)
    {
        var application = Compile(
            $$"""
            using FluentValidation;
            {{attribute}}
            public sealed class OldValidator : AbstractValidator<string>;
            """,
            generate: false);
        var host = Compile(HostSource, references: [application.Reference]);
        RuntimeHelpers.RunModuleConstructor(host.Assembly.ManifestModule.ModuleHandle);
        var services = new ServiceCollection();
        ValidatorRegistry.AddValidators(services, [host.Assembly]);
        services.ShouldBeEmpty();

        ValidatorRegistry.AddValidators(services, [application.Assembly]);
        services.Count.ShouldBe(2);
    }

    [Fact(DisplayName = "Validator generation is disabled when FluentValidation is absent")]
    public void GeneratorShouldRequireFluentValidationContract()
    {
        var compilation = CreateCompilation(HostSource, MissingDependencyAssembly);
        var fluentValidation = compilation.References.Single(reference =>
            Path.GetFileName(reference.Display) == FluentValidationFile);

        var result = Generate(compilation.RemoveReferences(fluentValidation));

        result.Source.ShouldBeEmpty();
    }

    internal static Module Compile(
        string source,
        bool generate = true,
        bool includeAdapter = true,
        MetadataReference[]? references = null)
    {
        var compilation = CreateCompilation(source, ValidatorsPrefix + Guid.NewGuid().ToString(TestMetadataNames.CompactGuidFormat), includeAdapter, references);
        var result = generate ? Generate(compilation) : (Compilation: (Compilation)compilation, Source: string.Empty);
        return Emit(result.Compilation, result.Source);
    }

    private static Module Emit(
        Compilation compilation,
        string generated)
    {
        using var stream = new MemoryStream();
        var emitted = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        emitted.Success.ShouldBeTrue(string.Join(Environment.NewLine, emitted.Diagnostics));
        var image = stream.ToArray();
        var reference = MetadataReference.CreateFromImage(image);
        stream.Position = 0;
        return new Module(AssemblyLoadContext.Default.LoadFromStream(stream), reference, generated, image);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RegisterAndUnload(
        byte[] image,
        Assembly? discoveryAssembly)
    {
        var context = new AssemblyLoadContext("Unloadable", isCollectible: true);
        using var stream = new MemoryStream(image);
        var assembly = context.LoadFromStream(stream);
        RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
        ValidatorRegistry.AddValidators(new ServiceCollection(), [discoveryAssembly ?? assembly]);
        var reference = new WeakReference(context);
        context.Unload();
        return reference;
    }

    private static CSharpCompilation CreateCompilation(
        string source,
        string name,
        bool includeAdapter = true,
        MetadataReference[]? references = null)
    {
        var paths = ((string)AppContext.GetData(TestMetadataNames.TrustedPlatformAssemblies)!).Split(Path.PathSeparator)
            .Where(path => includeAdapter || !Path.GetFileName(path).Contains(AdapterName, StringComparison.Ordinal));
        return CSharpCompilation.Create(
            name,
            [CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken)],
            paths.Select(path => MetadataReference.CreateFromFile(path)).Concat(references ?? []),
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                generalDiagnosticOption: ReportDiagnostic.Error,
                specificDiagnosticOptions: new Dictionary<string, ReportDiagnostic>
                {
                    [AssemblyIdentityMismatchId] = ReportDiagnostic.Suppress,
                    [AssemblyVersionMismatchId] = ReportDiagnostic.Suppress
                }));
    }

    private static (Compilation Compilation, string Source) Generate(CSharpCompilation compilation)
    {
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ValidatorRegistrationGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        diagnostics.ShouldBeEmpty();
        output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        return (output, string.Join(TestMetadataNames.SourceSeparator, driver.GetRunResult().Results.Single().GeneratedSources.Select(item => item.SourceText.ToString())));
    }

    internal sealed record Module(
        Assembly Assembly,
        MetadataReference Reference,
        string Generated,
        byte[] Image);

    private sealed class PeerValidatorGenerator(string source) : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            context.RegisterSourceOutput(context.CompilationProvider,
                (output, _) => output.AddSource(PeerHintName, source));
        }
    }

    private sealed class RejectingReferenceLoadContext(
        string rejectedName,
        bool invalidFile) : AssemblyLoadContext("Rejecting", isCollectible: true)
    {
        public int Attempts { get; private set; }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name != rejectedName)
            {
                return null;
            }

            Attempts++;
            if (invalidFile)
            {
                throw new FileLoadException("Reference cannot be loaded.");
            }

            throw new FileNotFoundException("Reference was not found.");
        }
    }
}
