using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Behaviors;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Behaviors;

public sealed partial class RequestBehaviorMetadataGeneratorTests
{
    private const string ContractsAssembly = "MessageContracts";
    private const string HelpersAssembly = "AdapterHelpers";
    private const string PairsAssembly = "Pairs";

    [Fact(DisplayName = "Events from domain-only contract assemblies receive generated behavior bindings")]
    public void GeneratorShouldDiscoverDomainOnlyContracts()
    {
        var contracts = CSharpCompilation.Create(ContractsAssembly,
            [CSharpSyntaxTree.ParseText("public sealed record ExternalEvent : PANiXiDA.Core.Domain.DomainEvents.DomainEvent;",
                cancellationToken: TestContext.Current.CancellationToken)], References(true),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var emit = contracts.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        emit.Success.ShouldBeTrue(string.Join(Environment.NewLine, emit.Diagnostics));
        var reference = MetadataReference.CreateFromImage(stream.ToArray());

        var source = Generate(Source + """
            public sealed class ExternalHandler : PANiXiDA.Core.Application.Messaging.EventBus.Handlers.IEventHandler<ExternalEvent>
            {
                public Task HandleAsync(ExternalEvent message, CancellationToken token) => Task.CompletedTask;
            }
            """, additionalReference: reference);

        source.ShouldContain("RegisterMessage(typeof(global::ExternalEvent), false)");
        source.ShouldContain("PublishDomainEventsBehavior<global::ExternalEvent, global::PANiXiDA.Core.ResultPattern.Result>");
    }

    [Fact(DisplayName = "Metadata generator skips types inside file-local or generic containers")]
    public void GeneratorShouldSkipUnsupportedContainingTypes()
    {
        var input = Source + """
            file class LocalContainer { public sealed class LocalRequest : IRequest<Result>; }
            public class GenericContainer<T>
            {
                public class Middle { public sealed class DeepRequest : IRequest<Result>; }
            }
            """;

        var source = Generate(input);

        source.ShouldNotContain("LocalRequest");
        source.ShouldNotContain("DeepRequest");
    }

    [Fact(DisplayName = "Metadata generator only unwraps framework task result types")]
    public void GeneratorShouldIgnoreUnrelatedTypesInTasksNamespace()
    {
        var input = Source + """
            namespace System.Threading.Tasks { public sealed class NotATask<T>; }
            public static class OtherHandler
            {
                public static System.Threading.Tasks.NotATask<Result<int>> Handle(Request message) => null!;
            }
            """;

        var source = Generate(input);

        source.ShouldNotContain("typeof(global::BaseBehavior), typeof(global::Request), typeof(global::PANiXiDA.Core.ResultPattern.Result<global::System.Int32>)");
    }

    [Fact(DisplayName = "Metadata generator discovers closed generic types and generic method registrations")]
    public void GeneratorShouldDiscoverReferencedTypesAndHandlerResults()
    {
        var source = Generate(Source + """
            public sealed class GenericRequest<T> : IRequest<Result>;
            public static class Registration
            {
                public static void Add<T>() {}
                public static void Configure<T>() where T : IRequest<Result>
                {
                    Add<Behavior<Request, Result>>();
                    Add<GenericRequest<int>>();
                    _ = typeof(Behavior<,>);
                    _ = typeof(Behavior<T, Result>);
                    _ = typeof(T);
                    _ = typeof(int[]);
                }
                public static Task<(Result<int>, string[])> Handle(Request message) => null!;
                public static ValueTask<Result> Handle(DerivedRequest message) => default;
                public static Result[] Other(Request message) => [];
            }
            """);

        source.ShouldContain("typeof(global::Behavior<global::Request, global::PANiXiDA.Core.ResultPattern.Result>)");
        source.ShouldContain("typeof(global::GenericRequest<global::System.Int32>)");
        source.ShouldContain("typeof(global::BaseBehavior), typeof(global::Request), typeof(global::PANiXiDA.Core.ResultPattern.Result<global::System.Int32>)");
        source.ShouldNotContain("typeof(T)");
    }

    [Fact(DisplayName = "Metadata generator skips inaccessible and unsupported message types")]
    public void GeneratorShouldSkipInaccessibleRequests()
    {
        var source = Generate(Source + """
            file sealed class FileRequest : IRequest<Result>;
            public class Container<T> { public sealed class NestedRequest : IRequest<Result>; }
            public static class Handler
            {
                private sealed class HiddenRequest : IRequest<Result>;
                private sealed class HiddenResult() : Result(true, []);
                public static System.Type Hidden => typeof(HiddenRequest);
                private static Result Handle(HiddenRequest message) => null!;
                private static HiddenResult Handle(Request message) => null!;
            }
            public sealed class UnrelatedRequest : IRequest<string>;
            public sealed class ArrayRequest : IRequest<Result[]>;
            """);

        source.ShouldNotContain("FileRequest");
        source.ShouldNotContain("HiddenRequest");
        source.ShouldNotContain("HiddenResult");
        source.ShouldNotContain("NestedRequest");
        source.ShouldNotContain("RegisterBinding(typeof(global::BaseBehavior), typeof(global::UnrelatedRequest)");
    }

    [Theory(DisplayName = "Metadata generator discovers types in referenced application and adapter helper assemblies")]
    [InlineData("PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Generation.RequestBehaviorMetadata")]
    [InlineData("PANiXiDA.Core.Application.Messaging.Mediator.Contracts.IRequest<int>")]
    public void GeneratorShouldInspectReferencedAdapterAssemblies(string referencedType)
    {
        var referencedCompilation = CSharpCompilation.Create(HelpersAssembly,
            [CSharpSyntaxTree.ParseText($$"""
                public class AdapterHelper
                {
                    public static System.Type Registry => typeof({{referencedType}});
                }
                """, cancellationToken: TestContext.Current.CancellationToken)], References(true), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        referencedCompilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
        var reference = MetadataReference.CreateFromImage(stream.ToArray());

        var source = Generate("public static class Registration { public static System.Type Helper => typeof(AdapterHelper); }", additionalReference: reference);

        source.ShouldContain("RegisterBehavior(typeof(global::AdapterHelper), 1,");
    }

    [Fact(DisplayName = "Request pair equality compares both compiler symbols")]
    public void RequestPairEqualityShouldCompareBothSymbols()
    {
        const string firstType = "A";
        const string secondType = "B";
        const string comparerName = "RequestPairComparer";
        const string source = $"class {firstType}; class {secondType};";
        var compilation = CSharpCompilation.Create(PairsAssembly, [CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken)]);
        var a = compilation.GetTypeByMetadataName(firstType)!;
        var b = compilation.GetTypeByMetadataName(secondType)!;
        var comparerType = typeof(RequestBehaviorMetadataGenerator).GetNestedType(comparerName, System.Reflection.BindingFlags.NonPublic)!;
        var comparer = (IEqualityComparer<(INamedTypeSymbol, INamedTypeSymbol)>)Activator.CreateInstance(comparerType, nonPublic: true)!;

        comparer.Equals((a, b), (a, b)).ShouldBeTrue();
        comparer.Equals((a, b), (a, a)).ShouldBeFalse();
        comparer.Equals((a, b), (b, b)).ShouldBeFalse();
    }
}
