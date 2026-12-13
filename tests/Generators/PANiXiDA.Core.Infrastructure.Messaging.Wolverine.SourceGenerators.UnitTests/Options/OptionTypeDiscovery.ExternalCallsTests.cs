using Microsoft.CodeAnalysis;

using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.OptionBindingGeneratorTests;

using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.GenericOptionTemplatesTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed partial class OptionTypeDiscoveryTests
{
    [Theory(DisplayName = "Option generator substitutes wrapper sequence types before external helper discovery")]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratorShouldSubstituteExternalSequence(bool asynchronous)
    {
        const string kafka = "PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations.WolverineKafkaConfiguration";
        var contract = asynchronous
            ? "System.Collections.Generic.IAsyncEnumerable<System.Action<Kafka>>"
            : "System.Collections.Generic.IEnumerable<System.Action<Kafka>>";
        var result = asynchronous ? "async System.Threading.Tasks.Task<System.Action<Kafka>>" : "System.Action<Kafka>";
        var body = asynchronous
            ? "await using var iterator = source.GetAsyncEnumerator(); await iterator.MoveNextAsync(); return iterator.Current;"
            : "using var iterator = source.GetEnumerator(); iterator.MoveNext(); return iterator.Current;";
        var library = CreateCompilation($$"""
            using Kafka = {{kafka}};
            public static class External
            {
                public static {{result}} First<TSequence>(TSequence source) where TSequence : {{contract}} { {{body}} }
            }
            """, "ExternalSequenceHelper");
        using var stream = new MemoryStream();
        library.Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
        var configure = asynchronous ? "_ = Forward(new Registration<int>(), kafka);" : "Forward(new Registration<int>(), kafka);";
        var forwardResult = asynchronous ? "async System.Threading.Tasks.Task" : "void";
        var forward = asynchronous ? "(await External.First(source))(kafka)" : "External.First(source)(kafka)";
        var registration = asynchronous ? AsyncEnumerableHelper : """
            public sealed class Registration<T> : System.Collections.Generic.IEnumerable<System.Action<Kafka>>
            {
                public System.Collections.Generic.IEnumerator<System.Action<Kafka>> GetEnumerator() { yield return kafka => kafka.AddKafkaBroker<Settings<T>>(); }
                System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
            }
            """;
        var compilation = CreateCompilation($$"""
            using Kafka = {{kafka}};
            public sealed class Settings<T> : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            public static class Host
            {
                public static void Configure(Kafka kafka) { {{configure}} }
                private static {{forwardResult}} Forward<TSequence>(TSequence source, Kafka kafka) where TSequence : {{contract}} => {{forward}};
            }
            {{registration}}
            """).AddReferences(MetadataReference.CreateFromImage(stream.ToArray()));

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::Settings<int>>");
    }

    [Fact(DisplayName = "Option generator discovers async iterators consumed by framework helpers")]
    public void GeneratorShouldDiscoverFrameworkAsyncEnumeration()
        => AssertDiscoversGenericHelper("_ = System.Threading.Tasks.Parallel.ForEachAsync(new Registration<int>(), (configure, token) => { configure(kafka); return System.Threading.Tasks.ValueTask.CompletedTask; });",
            AsyncEnumerableHelper, "int");

    [Fact(DisplayName = "Option generator exports async enumeration through a generic helper")]
    public void GeneratorShouldDiscoverReferencedFrameworkAsyncEnumeration()
        => AssertReferencedGenericRegistration(false,
            "public static class Setup<T> { public static void Register(Kafka kafka) => _ = System.Threading.Tasks.Parallel.ForEachAsync(new Registration<T>(), (configure, token) => { configure(kafka); return System.Threading.Tasks.ValueTask.CompletedTask; }); }" +
            AsyncEnumerableHelper.Replace("Settings<T>", "ExportedSettings<T>", StringComparison.Ordinal),
            "Setup<int>.Register(kafka);", string.Empty);

    private const string AsyncEnumerableHelper = """
        public sealed class Registration<T> : System.Collections.Generic.IAsyncEnumerable<System.Action<Kafka>>
        {
            public System.Collections.Generic.IAsyncEnumerator<System.Action<Kafka>> GetAsyncEnumerator(System.Threading.CancellationToken token = default) => Enumerate();
            private async System.Collections.Generic.IAsyncEnumerator<System.Action<Kafka>> Enumerate()
            {
                await System.Threading.Tasks.Task.Yield();
                yield return kafka => kafka.AddKafkaBroker<Settings<T>>();
            }
        }
        """;

    [Theory(DisplayName = "Option generator discovers async enumerator members consumed by framework helpers")]
    [InlineData("Current")]
    [InlineData("MoveNextAsync")]
    [InlineData("DisposeAsync")]
    public void GeneratorShouldDiscoverFrameworkAsyncEnumeratorMembers(string member)
        => AssertDiscoversGenericHelper("_ = System.Threading.Tasks.Parallel.ForEachAsync(new Registration<int>(kafka), (configure, token) => { configure(kafka); return System.Threading.Tasks.ValueTask.CompletedTask; });",
            $$"""
            sealed class Registration<T> : System.Collections.Generic.IAsyncEnumerable<System.Action<Kafka>>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public System.Collections.Generic.IAsyncEnumerator<System.Action<Kafka>> GetAsyncEnumerator(System.Threading.CancellationToken token = default) => new Enumerator<T>(kafka);
            }
            sealed class Enumerator<T> : System.Collections.Generic.IAsyncEnumerator<System.Action<Kafka>>
            {
                private readonly Kafka kafka;
                private bool moved;
                public Enumerator(Kafka kafka) => this.kafka = kafka;
                public System.Action<Kafka> Current { get { {{(member == "Current" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return _ => { }; } }
                public System.Threading.Tasks.ValueTask<bool> MoveNextAsync()
                {
                    var result = !moved;
                    moved = true;
                    {{(member == "MoveNextAsync" ? "if (result) kafka.AddKafkaBroker<Settings<T>>();" : "")}}
                    return new(result);
                }
                public System.Threading.Tasks.ValueTask DisposeAsync() { {{(member == "DisposeAsync" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return default; }
            }
            """, "int");

    [Theory(DisplayName = "Option generator discovers dictionary lookups consumed by framework helpers")]
    [InlineData("new Registration<int>().GetValueOrDefault(\"key\")(kafka);")]
    [InlineData("System.Collections.Generic.IReadOnlyDictionary<string, System.Action<Kafka>> values = new Registration<int>(); values.GetValueOrDefault(\"key\")(kafka);")]
    public void GeneratorShouldDiscoverFrameworkDictionary(string call)
        => AssertDiscoversGenericHelper(call, DictionaryHelper, "int", imports: "using System.Collections.Generic;");

    [Fact(DisplayName = "Option generator exports dictionary lookups through a generic helper")]
    public void GeneratorShouldDiscoverReferencedFrameworkDictionary()
        => AssertReferencedGenericRegistration(false,
            "public static class Setup<T> { public static void Register(Kafka kafka) => new Registration<T>().GetValueOrDefault(\"key\")(kafka); }" +
            DictionaryHelper.Replace("Settings<T>", "ExportedSettings<T>", StringComparison.Ordinal),
            "Setup<int>.Register(kafka);", string.Empty, imports: "using System.Collections.Generic;");

    private const string DictionaryHelper = """
        public sealed class Registration<T> : System.Collections.Generic.IReadOnlyDictionary<string, System.Action<Kafka>>
        {
            public int Count => 1;
            public System.Collections.Generic.IEnumerable<string> Keys => ["key"];
            public System.Collections.Generic.IEnumerable<System.Action<Kafka>> Values => [];
            public System.Action<Kafka> this[string key] => _ => { };
            public bool ContainsKey(string key) => true;
            public bool TryGetValue(string key, out System.Action<Kafka> value)
            {
                value = kafka => kafka.AddKafkaBroker<Settings<T>>();
                return true;
            }
            public System.Collections.Generic.IEnumerator<System.Collections.Generic.KeyValuePair<string, System.Action<Kafka>>> GetEnumerator()
            {
                yield return new("key", _ => { });
            }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
        """;

    [Theory(DisplayName = "Option generator discovers collection fast paths consumed by framework helpers")]
    [InlineData("new System.Collections.Generic.List<System.Action<Kafka>>(new Registration<int>(kafka))[0](kafka);", "CopyTo")]
    [InlineData("new System.Collections.Generic.List<System.Action<Kafka>>(new Registration<int>(kafka))[0](kafka);", "Count")]
    [InlineData("System.Linq.Enumerable.ElementAt(new Registration<int>(kafka), 0)(kafka);", "Item")]
    [InlineData("_ = System.Linq.Enumerable.Contains(new Registration<int>(kafka), _ => { });", "Contains")]
    [InlineData("((System.Action<Kafka>)new System.Collections.ArrayList(new Registration<int>(kafka))[0]!)(kafka);", "CopyTo")]
    public void GeneratorShouldDiscoverFrameworkCollection(string call, string member)
        => AssertDiscoversGenericHelper(call, CollectionHelper(member), "int");

    [Fact(DisplayName = "Option generator exports framework collection fast paths through a generic helper")]
    public void GeneratorShouldDiscoverReferencedFrameworkCollection()
        => AssertReferencedGenericRegistration(false,
            "public static class Setup<T> { public static void Register(Kafka kafka) => new System.Collections.Generic.List<System.Action<Kafka>>(new Registration<T>(kafka))[0](kafka); }" +
            CollectionHelper("CopyTo").Replace("Settings<T>", "ExportedSettings<T>", StringComparison.Ordinal),
            "Setup<int>.Register(kafka);", string.Empty);

    private static string CollectionHelper(string member)
        => $$"""
            public sealed class Registration<T> : System.Collections.Generic.IList<System.Action<Kafka>>, System.Collections.ICollection
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public int Count { get { {{(member == "Count" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return 1; } }
                public bool IsReadOnly => true;
                public bool IsSynchronized => false;
                public object SyncRoot => this;
                public System.Action<Kafka> this[int index] { get => {{(member == "Item" ? "target => target.AddKafkaBroker<Settings<T>>()" : "_ => { }")}}; set { } }
                public void CopyTo(System.Action<Kafka>[] array, int index) => array[index] = {{(member == "CopyTo" ? "target => target.AddKafkaBroker<Settings<T>>()" : "_ => { }")}};
                public void CopyTo(System.Array array, int index) => array.SetValue((System.Action<Kafka>)({{(member == "CopyTo" ? "target => target.AddKafkaBroker<Settings<T>>()" : "_ => { }")}}), index);
                public bool Contains(System.Action<Kafka> item) { {{(member == "Contains" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return false; }
                public int IndexOf(System.Action<Kafka> item) => 0;
                public void Add(System.Action<Kafka> item) { }
                public void Insert(int index, System.Action<Kafka> item) { }
                public bool Remove(System.Action<Kafka> item) => false;
                public void RemoveAt(int index) { }
                public void Clear() { }
                public System.Collections.Generic.IEnumerator<System.Action<Kafka>> GetEnumerator() { yield return _ => { }; }
                System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
            }
            """;

    [Theory(DisplayName = "Option generator discovers closed enumerators consumed by framework helpers")]
    [InlineData("System.Linq.Enumerable.ToArray(new Registration<int>())[0](kafka);")]
    [InlineData("System.Linq.Enumerable.First(new Registration<int>())(kafka);")]
    [InlineData("new System.Collections.Generic.List<System.Action<Kafka>>(new Registration<int>())[0](kafka);")]
    [InlineData("System.Linq.Enumerable.First(System.Linq.Enumerable.Select(new Registration<int>(), value => value))(kafka);")]
    [InlineData("System.Collections.Generic.IEnumerable<System.Action<Kafka>> sequence = new Registration<int>(); System.Linq.Enumerable.First(sequence)(kafka);")]
    [InlineData("System.Linq.Enumerable.First(System.Linq.Enumerable.Cast<System.Action<Kafka>>(new Registration<int>()))(kafka);")]
    [InlineData("Forward(new Registration<int>(), kafka);")]
    [InlineData("_ = System.Linq.Enumerable.ToArray<System.Action<Kafka>>(null!); System.Array.Sort(new[] { 2, 1 }); System.Linq.Enumerable.First(new Registration<int>())(kafka);")]
    public void GeneratorShouldDiscoverFrameworkEnumeration(string call)
        => AssertDiscoversGenericHelper(call,
            """
            static void Forward<T>(Registration<T> source, Kafka kafka) => System.Linq.Enumerable.First(source)(kafka);
            sealed class Registration<T> : System.Collections.Generic.IEnumerable<System.Action<Kafka>>
            {
                public System.Collections.Generic.IEnumerator<System.Action<Kafka>> GetEnumerator()
                {
                    yield return kafka => kafka.AddKafkaBroker<Settings<T>>();
                }
                System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
            }
            """, "int");

    [Theory(DisplayName = "Option generator discovers enumerator members consumed by framework helpers")]
    [InlineData("Current")]
    [InlineData("MoveNext")]
    [InlineData("Dispose")]
    public void GeneratorShouldDiscoverFrameworkEnumeratorMembers(string member)
        => AssertDiscoversGenericHelper("System.Linq.Enumerable.First(new Registration<int>(kafka))(kafka);",
            $$"""
            sealed class Registration<T> : System.Collections.Generic.IEnumerable<System.Action<Kafka>>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public System.Collections.Generic.IEnumerator<System.Action<Kafka>> GetEnumerator() => new Enumerator<T>(kafka);
                System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
            }
            sealed class Enumerator<T> : System.Collections.Generic.IEnumerator<System.Action<Kafka>>
            {
                private readonly Kafka kafka;
                public Enumerator(Kafka kafka) => this.kafka = kafka;
                public System.Action<Kafka> Current { get { {{(member == "Current" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return _ => { }; } }
                object System.Collections.IEnumerator.Current => Current;
                public bool MoveNext() { {{(member == "MoveNext" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return true; }
                public void Reset() { }
                public void Dispose() { {{(member == "Dispose" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} }
            }
            """, "int");
}
