using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Behaviors;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Generation;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Behaviors;

public sealed partial class RequestBehaviorMetadataGeneratorTests
{
    private const string LazyAssemblyPrefix = "LazyMetadata_";
    private const string GeneratedAssembly = "GeneratedMetadataTest";
    private const string TypesFile = "Types.cs";
    private const string BehaviorTypeName = "BaseBehavior";
    private const string RequestTypeName = "Request";

    [Fact(DisplayName = "Generated message registration rejects a missing type")]
    public void RegisterMessageShouldRejectMissingType()
    {
        Should.Throw<ArgumentNullException>(() => RequestBehaviorMetadata.RegisterMessage(null!, false));
    }

    private const string Source = """
        using System.Threading;
        using System.Threading.Tasks;
        using PANiXiDA.Core.Application.Messaging.Mediator.Contracts;
        using PANiXiDA.Core.Application.Messaging.Behaviors.Abstractions;
        using PANiXiDA.Core.ResultPattern;
        public record Request(int Value) : ICommand<Result>;
        public sealed record DerivedRequest(int Value) : Request(Value);
        public sealed class Dependency;
        public class Behavior<TRequest, TResult>(Dependency dependency) : IAfterMessageBehavior<TRequest, TResult>
            where TRequest : IRequest<TResult> where TResult : Result
        {
            public Task AfterAsync(TRequest message, TResult result, CancellationToken token) => Task.CompletedTask;
        }
        public sealed class NeedsDefaultConstructor<TRequest, TResult> : IAfterMessageBehavior<TRequest, TResult>
            where TRequest : IRequest<TResult>, new() where TResult : Result
        {
            public Task AfterAsync(TRequest message, TResult result, CancellationToken token) => Task.CompletedTask;
        }
        public sealed class BaseBehavior : IAfterMessageBehavior<Request, Result>
        {
            public Task AfterAsync(Request message, Result result, CancellationToken token) => Task.CompletedTask;
        }
        """;

    [Fact(DisplayName = "Metadata generator emits compilable constructors, inherited requests, and constrained bindings")]
    public void GeneratorShouldPreserveConstructorsInheritanceAndConstraints()
    {
        var source = Generate(Source);

        source.ShouldContain("typeof(global::Behavior<global::DerivedRequest, global::PANiXiDA.Core.ResultPattern.Result>)");
        source.ShouldContain("new global::System.Type[] { typeof(global::Dependency) }");
        source.ShouldContain("typeof(global::BaseBehavior), typeof(global::DerivedRequest)");
        const string openBehavior = "RegisterBehavior(typeof(global::Behavior<,>),";
        const string emptyParameters = "new global::System.Type[] {  });";
        var registrations = source.Split('\n');
        registrations.Single(line => line.Contains(openBehavior, StringComparison.Ordinal)).ShouldEndWith(emptyParameters);
        var constrainedBindings = registrations
            .Where(line => line.Contains("RegisterBinding(typeof(global::NeedsDefaultConstructor<,>)")).ToArray();
        constrainedBindings.ShouldNotBeEmpty();
        constrainedBindings.ShouldAllBe(line => line.EndsWith(", null);", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "Metadata generator output does not change when a behavior method body changes")]
    public void GeneratorShouldKeepMetadataStableForMethodBodyChanges()
    {
        var original = Generate(Source);
        var changed = Generate(Source.Replace("Task.CompletedTask", "Task.Delay(1)"));

        changed.ShouldBe(original);
    }

    [Theory(DisplayName = "Metadata lookup initializes the assembly that declares the behavior or message")]
    [InlineData(false)]
    [InlineData(true)]
    public void MetadataLookupShouldInitializeDeclaringAssembly(bool resolveBindingFirst)
    {
        var source = Source;
        var generated = Generate(source);
        var compilation = CSharpCompilation.Create(LazyAssemblyPrefix + Guid.NewGuid().ToString(TestMetadataNames.CompactGuidFormat),
            [CSharpSyntaxTree.ParseText(source, path: TypesFile, cancellationToken: TestContext.Current.CancellationToken),
                CSharpSyntaxTree.ParseText(generated, path: TestMetadataNames.BehaviorHintName, cancellationToken: TestContext.Current.CancellationToken)], References(true),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var emitResult = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        emitResult.Success.ShouldBeTrue(string.Join(Environment.NewLine, emitResult.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(stream.ToArray());
        var behaviorType = assembly.GetType(BehaviorTypeName, throwOnError: true)!;

        if (resolveBindingFirst)
        {
            var requestType = assembly.GetType(RequestTypeName, throwOnError: true)!;
            RequestBehaviorMetadata.TryResolve(
                typeof(PANiXiDA.Core.Application.Messaging.Mediator.Behaviors.PublishDomainEventsBehavior<,>),
                requestType, typeof(Result), typeof(IAfterMessageBehavior<,>), out var closedBehavior).ShouldBeTrue();
            closedBehavior.ShouldNotBeNull();
        }

        var metadata = RequestBehaviorMetadata.GetBehavior(behaviorType);

        metadata.PublicConstructorCount.ShouldBe(1);
        metadata.Contracts.ShouldContain(typeof(IAfterMessageBehavior<,>));
    }

    [Fact(DisplayName = "Generated metadata implementation is file-local and cannot collide with consumer types")]
    public void GeneratorShouldIsolateGeneratedImplementation()
    {
        var input = Source + "public static class GeneratedWolverineRequestBehaviors;";

        var source = Generate(input);

        source.ShouldStartWith("#nullable enable");
        source.ShouldContain("file static class GeneratedWolverineRequestBehaviors");
        source.ShouldContain("#pragma warning disable CA2255");
    }

    [Theory(DisplayName = "Metadata generator remains inactive without the adapter or required contracts")]
    [InlineData("")]
    [InlineData("namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Generation { public class RequestBehaviorMetadata; }")]
    public void GeneratorShouldSkipCompilationsWithoutRequiredReferences(string source)
    {
        Generate(source, includePackages: false).ShouldBeEmpty();
    }

    [Fact(DisplayName = "Metadata generator emits nothing when no behaviors are available")]
    public void GeneratorShouldSkipEmptyRegistrations()
    {
        const string source = """
            namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Generation { public class RequestBehaviorMetadata; }
            namespace PANiXiDA.Core.Application.Messaging.Behaviors.Abstractions
            {
                public interface IBeforeMessageBehavior<TRequest>;
                public interface IAfterMessageBehavior<TRequest, TResult>;
                public interface IFinallyMessageBehavior<TRequest, TResult>;
            }
            namespace PANiXiDA.Core.Application.Messaging.Mediator.Handlers { public interface IRequestHandler<TRequest, TResult>; }
            namespace PANiXiDA.Core.Application.Messaging.Mediator.Contracts { public interface IRequest<T>; }
            namespace PANiXiDA.Core.ResultPattern { public class Result; }
            """;

        Generate(source, includePackages: false).ShouldBeEmpty();
        Generate(source.Replace("public interface IRequest<T>;", ""), includePackages: false).ShouldBeEmpty();
        Generate(source.Replace("public class Result;", ""), includePackages: false).ShouldBeEmpty();
    }

    [Fact(DisplayName = "Metadata generator tolerates incomplete generic expressions during editing")]
    public void GeneratorShouldTolerateIncompleteSource()
    {
        var source = Generate(Source + "public class Incomplete { public void Run() { Missing<Unknown>(); } }", requireValidCompilation: false);

        source.ShouldContain("typeof(global::Behavior<,>)");
        source.ShouldNotContain("Missing");
    }

    private static IEnumerable<MetadataReference> References(bool includePackages)
    {
        return ((string)AppContext.GetData(TestMetadataNames.TrustedPlatformAssemblies)!).Split(Path.PathSeparator)
            .Where(path => includePackages || !Path.GetFileName(path).StartsWith(TestMetadataNames.PackagePrefix, StringComparison.Ordinal))
            .Select(path => MetadataReference.CreateFromFile(path));
    }

    private static string Generate(string source, bool requireValidCompilation = true, bool includePackages = true, MetadataReference? additionalReference = null)
    {
        var references = References(includePackages);
        if (additionalReference is not null)
        {
            references = references.Append(additionalReference);
        }

        var compilation = CSharpCompilation.Create(GeneratedAssembly, [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new RequestBehaviorMetadataGenerator());

        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);

        diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        if (requireValidCompilation)
        {
            output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        }

        return string.Join(TestMetadataNames.SourceSeparator, driver.GetRunResult().Results.Single().GeneratedSources.Select(item => item.SourceText.ToString()));
    }
}
