using Microsoft.CodeAnalysis;

using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.OptionBindingGeneratorTests;

using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.GenericOptionTemplatesTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed partial class OptionTypeDiscoveryTests
{
    [Theory(DisplayName = "Option generator preserves registrations in standard async builders")]
    [InlineData("System.Action run = async () => { await System.Threading.Tasks.Task.Yield(); kafka.AddKafkaBroker<Settings<int>>(); }; run();")]
    [InlineData("System.Func<System.Threading.Tasks.Task<int>> run = async () => { await System.Threading.Tasks.Task.Yield(); kafka.AddKafkaBroker<Settings<int>>(); return 0; }; _ = run();")]
    public void GeneratorShouldPreserveStandardAsyncBuilder(string call)
        => AssertDiscoversGenericHelper(call, "", "int");

    [Theory(DisplayName = "Option generator discovers closed custom async builder members")]
    [InlineData("Create", false)]
    [InlineData("Task", false)]
    [InlineData("Start", false)]
    [InlineData("SetStateMachine", false)]
    [InlineData("SetException", false)]
    [InlineData("SetResult", false)]
    [InlineData("AwaitOnCompleted", false)]
    [InlineData("AwaitUnsafeOnCompleted", false)]
    [InlineData("Create", true)]
    public void GeneratorShouldDiscoverAsyncBuilder(string member, bool overrideBuilder)
        => AssertDiscoversGenericHelper("_ = AsyncRegistration.Run<int>();", AsyncBuilderHelper(member, overrideBuilder), "int");

    [Theory(DisplayName = "Option generator discovers custom async builders for lambdas and local functions")]
    [InlineData("System.Func<RegistrationTask<int>> run = async () => { await System.Threading.Tasks.Task.Yield(); return 0; }; _ = run();")]
    [InlineData("_ = Run(); async RegistrationTask<int> Run() { await System.Threading.Tasks.Task.Yield(); return 0; }")]
    public void GeneratorShouldDiscoverAnonymousAsyncBuilder(string call)
        => AssertDiscoversGenericHelper(call, AsyncBuilderHelper("Create"), "int");

    [Theory(DisplayName = "Option generator discovers custom async builder templates through a metadata-only helper")]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratorShouldDiscoverReferencedAsyncBuilder(bool consumerAsync)
        => AssertReferencedGenericRegistration(false, AsyncBuilderHelper("Start", option: "ExportedSettings"),
            consumerAsync ? "_ = Consumer.Run();" : "_ = AsyncRegistration.Run<int>();",
            "public static class Consumer { public static async RegistrationTask<int> Run() { await System.Threading.Tasks.Task.Yield(); return 0; } }");

    [Fact(DisplayName = "Option generator accepts metadata-only custom tasks without registration templates")]
    public void GeneratorShouldAcceptUnannotatedMetadataAsyncBuilder()
    {
        var library = CreateCompilation(AsyncBuilderHelper(""), "PlainAsyncBuilder");
        using var stream = new MemoryStream();
        library.Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
        var compilation = CreateCompilation("""
            using Kafka = PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations.WolverineKafkaConfiguration;
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            public static class Host
            {
                public static void Configure(Kafka kafka) { _ = Run(); kafka.AddKafkaBroker<Settings>(); }
                public static async RegistrationTask<int> Run() { await System.Threading.Tasks.Task.Yield(); return 0; }
            }
            """).AddReferences(MetadataReference.CreateFromImage(stream.ToArray()));

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::Settings>");
    }

    private static string AsyncBuilderHelper(string member, bool overrideBuilder = false, string option = "Settings")
    {
        var registration = "((Kafka)null!).AddKafkaBroker<" + option + "<T>>();";
        return $$"""
            public static class AsyncRegistration
            {
                {{(overrideBuilder ? "[System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(RegistrationBuilder<>))]" : "")}}
                public static async {{(overrideBuilder ? "System.Threading.Tasks.Task<T>" : "RegistrationTask<T>")}} Run<T>()
                {
                    await System.Threading.Tasks.Task.Yield();
                    return default!;
                }
            }
            [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(RegistrationBuilder<>))]
            public struct RegistrationTask<T>(System.Threading.Tasks.Task<T> task)
            {
                public System.Runtime.CompilerServices.TaskAwaiter<T> GetAwaiter() => task.GetAwaiter();
            }
            public struct RegistrationBuilder<T>
            {
                private System.Runtime.CompilerServices.AsyncTaskMethodBuilder<T> inner;
                public static RegistrationBuilder<T> Create() { {{(member == "Create" ? registration : "")}} return new() { inner = System.Runtime.CompilerServices.AsyncTaskMethodBuilder<T>.Create() }; }
                public {{(overrideBuilder ? "System.Threading.Tasks.Task<T>" : "RegistrationTask<T>")}} Task { get { {{(member == "Task" ? registration : "")}} return {{(overrideBuilder ? "inner.Task" : "new(inner.Task)")}}; } }
                public void SetResult(T result) { {{(member == "SetResult" ? registration : "")}} inner.SetResult(result); }
                public void SetException(System.Exception error) { {{(member == "SetException" ? registration : "")}} inner.SetException(error); }
                public void SetStateMachine(System.Runtime.CompilerServices.IAsyncStateMachine state) { {{(member == "SetStateMachine" ? registration : "")}} inner.SetStateMachine(state); }
                public void Start<TState>(ref TState state) where TState : System.Runtime.CompilerServices.IAsyncStateMachine
                { {{(member == "Start" ? registration : "")}} inner.Start(ref state); }
                public void AwaitOnCompleted<TAwaiter, TState>(ref TAwaiter awaiter, ref TState state)
                    where TAwaiter : System.Runtime.CompilerServices.INotifyCompletion where TState : System.Runtime.CompilerServices.IAsyncStateMachine
                { {{(member == "AwaitOnCompleted" ? registration : "")}} inner.AwaitOnCompleted(ref awaiter, ref state); }
                public void AwaitUnsafeOnCompleted<TAwaiter, TState>(ref TAwaiter awaiter, ref TState state)
                    where TAwaiter : System.Runtime.CompilerServices.ICriticalNotifyCompletion where TState : System.Runtime.CompilerServices.IAsyncStateMachine
                { {{(member == "AwaitUnsafeOnCompleted" ? registration : "")}} inner.AwaitUnsafeOnCompleted(ref awaiter, ref state); }
            }
            """;
    }

    [Theory(DisplayName = "Option generator discovers closed options through awaiter continuation methods")]
    [InlineData("System.Runtime.CompilerServices.INotifyCompletion", "void System.Runtime.CompilerServices.INotifyCompletion.OnCompleted(System.Action continuation) { kafka.AddKafkaBroker<Settings<T>>(); continuation(); }")]
    [InlineData("System.Runtime.CompilerServices.ICriticalNotifyCompletion", "void System.Runtime.CompilerServices.INotifyCompletion.OnCompleted(System.Action continuation) => throw new System.NotSupportedException(); void System.Runtime.CompilerServices.ICriticalNotifyCompletion.UnsafeOnCompleted(System.Action continuation) { kafka.AddKafkaBroker<Settings<T>>(); continuation(); }")]
    public void GeneratorShouldDiscoverAwaiterContinuation(string contract, string continuation)
        => AssertDiscoversGenericHelper(
            "_ = Run(kafka);",
            $$"""
            static async System.Threading.Tasks.Task Run(Kafka kafka) => await new Registration<int>(kafka);
            sealed class Registration<T>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public Awaiter GetAwaiter() => new(kafka);
                public sealed class Awaiter : {{contract}}
                {
                    private readonly Kafka kafka;
                    public Awaiter(Kafka kafka) => this.kafka = kafka;
                    public bool IsCompleted => false;
                    public void GetResult() { }
                    {{continuation}}
                }
            }
            """,
            "int");

    [Fact(DisplayName = "Option generator discovers a continuation behind an awaiter interface")]
    public void GeneratorShouldDiscoverInterfaceAwaiterContinuation()
        => AssertDiscoversGenericHelper(
            "_ = Run(kafka);",
            """
            static async System.Threading.Tasks.Task Run(Kafka kafka) => await new Registration<int>(kafka);
            sealed class Registration<T>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public IAwaiter GetAwaiter() => new Awaiter<T>(kafka);
            }
            interface IAwaiter : System.Runtime.CompilerServices.INotifyCompletion
            {
                bool IsCompleted { get; }
                void GetResult();
            }
            sealed class Awaiter<T> : IAwaiter
            {
                private readonly Kafka kafka;
                public Awaiter(Kafka kafka) => this.kafka = kafka;
                public bool IsCompleted => false;
                public void GetResult() { }
                void System.Runtime.CompilerServices.INotifyCompletion.OnCompleted(System.Action continuation)
                {
                    kafka.AddKafkaBroker<Settings<T>>();
                    continuation();
                }
            }
            """,
            "int");

    [Fact(DisplayName = "Option generator selects awaiter continuation from the declared generic constraint")]
    public void GeneratorShouldDiscoverConstrainedAwaiterContinuation()
        => AssertDiscoversGenericHelper(
            "_ = Run(new Awaiter<int>(kafka));",
            """
            static async System.Threading.Tasks.Task Run<TAwaiter>(TAwaiter awaiter) where TAwaiter : IAwaiter
                => await new Registration<TAwaiter>(awaiter);
            sealed class Registration<TAwaiter>(TAwaiter awaiter)
            {
                public TAwaiter GetAwaiter() => awaiter;
            }
            interface IAwaiter : System.Runtime.CompilerServices.INotifyCompletion
            {
                bool IsCompleted { get; }
                void GetResult();
            }
            sealed class Awaiter<T> : IAwaiter, System.Runtime.CompilerServices.ICriticalNotifyCompletion
            {
                private readonly Kafka kafka;
                public Awaiter(Kafka kafka) => this.kafka = kafka;
                public bool IsCompleted => false;
                public void GetResult() { }
                void System.Runtime.CompilerServices.INotifyCompletion.OnCompleted(System.Action continuation)
                {
                    kafka.AddKafkaBroker<Settings<T>>();
                    continuation();
                }
                void System.Runtime.CompilerServices.ICriticalNotifyCompletion.UnsafeOnCompleted(System.Action continuation)
                    => throw new System.NotSupportedException();
            }
            """,
            "int");

    [Theory(DisplayName = "Option generator discovers closed options through the await of asynchronous disposal")]
    [InlineData("true", "public void GetResult() => kafka.AddKafkaBroker<Settings<T>>(); public void OnCompleted(System.Action continuation) => continuation();")]
    [InlineData("false", "public void GetResult() { } public void OnCompleted(System.Action continuation) { kafka.AddKafkaBroker<Settings<T>>(); continuation(); }")]
    public void GeneratorShouldDiscoverAsyncDisposalAwaiter(string completed, string methods)
        => AssertDiscoversGenericHelper(
            "_ = Run(kafka);",
            $$"""
            static async System.Threading.Tasks.Task Run(Kafka kafka)
            {
                await using (new Registration<int>(kafka)) { }
            }
            sealed class Registration<T>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public Disposal DisposeAsync() => new(kafka);
                public sealed class Disposal
                {
                    private readonly Kafka kafka;
                    public Disposal(Kafka kafka) => this.kafka = kafka;
                    public Awaiter GetAwaiter() => new(kafka);
                }
                public sealed class Awaiter : System.Runtime.CompilerServices.INotifyCompletion
                {
                    private readonly Kafka kafka;
                    public Awaiter(Kafka kafka) => this.kafka = kafka;
                    public bool IsCompleted => {{completed}};
                    {{methods}}
                }
            }
            """,
            "int");

    [Theory(DisplayName = "Option generator discovers closed options through await foreach")]
    [InlineData("public Result MoveNextAsync() => new(kafka);", "")]
    [InlineData("public System.Threading.Tasks.ValueTask<bool> MoveNextAsync() => new(false);", "public Result DisposeAsync() => new(kafka);")]
    public void GeneratorShouldDiscoverAsyncEnumerationAwaiter(string moveNext, string dispose)
        => AssertDiscoversGenericHelper(
            "_ = Run(kafka);",
            $$"""
            static async System.Threading.Tasks.Task Run(Kafka kafka)
            {
                await foreach (var item in new Registration<int>(kafka)) { }
            }
            sealed class Registration<T>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public Enumerator GetAsyncEnumerator() => new(kafka);
                public sealed class Enumerator
                {
                    private readonly Kafka kafka;
                    public Enumerator(Kafka kafka) => this.kafka = kafka;
                    public int Current => 0;
                    {{moveNext}}
                    {{dispose}}
                }
                public sealed class Result
                {
                    private readonly Kafka kafka;
                    public Result(Kafka kafka) => this.kafka = kafka;
                    public Awaiter GetAwaiter() => new(kafka);
                }
                public sealed class Awaiter : System.Runtime.CompilerServices.INotifyCompletion
                {
                    private readonly Kafka kafka;
                    public Awaiter(Kafka kafka) => this.kafka = kafka;
                    public bool IsCompleted => true;
                    public bool GetResult() { kafka.AddKafkaBroker<Settings<T>>(); return false; }
                    public void OnCompleted(System.Action continuation) => continuation();
                }
            }
            """,
            "int");

    [Fact(DisplayName = "Option generator discovers disposal inside a generic local function and lambda")]
    public void GeneratorShouldDiscoverUsingInsideGenericLambda()
        => AssertDiscoversGenericHelper(
            "Run<int>(); void Run<T>() { System.Action action = () => { using var registration = new Registration<T>(kafka); }; action(); }",
            "sealed class Registration<T>(Kafka kafka) : System.IDisposable { public void Dispose() => kafka.AddKafkaBroker<Settings<T>>(); }",
            "int");
}
