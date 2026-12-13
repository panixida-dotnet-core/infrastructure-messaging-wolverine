using Microsoft.CodeAnalysis;

using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.OptionBindingGeneratorTests;

using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.GenericOptionTemplatesTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed partial class OptionTypeDiscoveryTests
{
    [Theory(DisplayName = "Option generator discovers closed formatting callbacks in interpolated strings")]
    [InlineData("_ = $\"{new Registration<int>(kafka)}\";", "class", "object", "ToString")]
    [InlineData("_ = $\"{(object)new Registration<int>(kafka)}\";", "class", "object", "ToString")]
    [InlineData("_ = $\"value: {new Registration<int>(kafka):custom}\";", "struct", "System.IFormattable", "Format")]
    [InlineData("_ = $\"{new Registration<int>(kafka),10}\";", "class", "System.ISpanFormattable", "TryFormat")]
    [InlineData("System.FormattableString value = $\"{new Registration<int>(kafka)}\"; _ = value.ToString();", "class", "object", "ToString")]
    [InlineData("_ = $\"{(System.IFormattable)new Registration<int>(kafka)}\";", "class", "System.IFormattable", "Format")]
    public void GeneratorShouldDiscoverFormattingCallback(string call, string kind, string contract, string member)
        => AssertDiscoversGenericHelper(call,
            $$"""
            {{kind}} Registration<T> : {{contract}}
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public override string ToString() { {{(member == "ToString" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return "registered"; }
                public string ToString(string format, System.IFormatProvider provider) { {{(member == "Format" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return "registered"; }
                public bool TryFormat(System.Span<char> destination, out int charsWritten, System.ReadOnlySpan<char> format, System.IFormatProvider provider)
                {
                    {{(member == "TryFormat" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}}
                    charsWritten = 0;
                    return true;
                }
            }
            """, "int");

    [Theory(DisplayName = "Option generator discovers formatting callbacks behind framework composite formatting")]
    [InlineData("_ = string.Format(\"{0}\", new Registration<int>(kafka));")]
    [InlineData("_ = string.Format(System.Globalization.CultureInfo.InvariantCulture, \"{0}\", new Registration<int>(kafka));")]
    [InlineData("_ = string.Concat(new Registration<int>(kafka));")]
    [InlineData("_ = string.Join(\",\", new[] { new Registration<int>(kafka) });")]
    [InlineData("_ = new System.Text.StringBuilder().Append(new Registration<int>(kafka));")]
    [InlineData("System.Console.WriteLine(new Registration<int>(kafka));")]
    [InlineData("_ = \"prefix\" + new Registration<int>(kafka);")]
    [InlineData("var value = \"prefix\"; value += new Registration<int>(kafka);")]
    public void GeneratorShouldDiscoverCompositeFormattingCallback(string call)
        => AssertDiscoversGenericHelper(call,
            """
            sealed class Registration<T>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public override string ToString() { kafka.AddKafkaBroker<Settings<T>>(); return "registered"; }
            }
            """, "int");

    [Theory(DisplayName = "Option generator discovers callbacks invoked by framework comparers")]
    [InlineData("_ = System.Collections.Generic.EqualityComparer<Registration<int>>.Default.GetHashCode(new Registration<int>(kafka));", "hash")]
    [InlineData("_ = new System.Collections.Generic.HashSet<Registration<int>> { new Registration<int>(kafka) };", "hash")]
    [InlineData("_ = System.Collections.Generic.EqualityComparer<Registration<int>>.Default.Equals(new Registration<int>(kafka), new Registration<int>(kafka));", "equals")]
    [InlineData("_ = System.Collections.Generic.EqualityComparer<Registration<int>>.Default.Equals(new Registration<int>(kafka), new Registration<int>(kafka));", "equatable")]
    [InlineData("_ = System.Collections.Generic.Comparer<Registration<int>>.Default.Compare(new Registration<int>(kafka), new Registration<int>(kafka));", "compare")]
    [InlineData("var values = new System.Collections.Generic.List<Registration<int>> { new Registration<int>(kafka), new Registration<int>(kafka) }; values.Sort();", "compare")]
    public void GeneratorShouldDiscoverComparerCallback(string call, string member)
        => AssertDiscoversGenericHelper(call,
            $$"""
            sealed class Registration<T> : System.IComparable<Registration<T>>{{(member == "equatable" ? ", System.IEquatable<Registration<T>>" : "")}}
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public override int GetHashCode() { {{(member == "hash" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return 1; }
                public override bool Equals(object value) { {{(member == "equals" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return true; }
                public bool Equals(Registration<T> value) { {{(member == "equatable" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return true; }
                public int CompareTo(Registration<T> value) { {{(member == "compare" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return 0; }
            }
            """, "int");

    [Theory(DisplayName = "Option generator discovers metadata-only interface property and event callbacks")]
    [InlineData("get")]
    [InlineData("set")]
    [InlineData("add")]
    [InlineData("remove")]
    public void GeneratorShouldDiscoverInterfaceAccessorCallback(string member)
        => AssertReferencedGenericRegistration(false,
            $$"""
            public interface ICallback { int Value { get; set; } event System.Action Changed; }
            public static class External
            {
                public static void Invoke(ICallback source)
                {
                    _ = source.Value;
                    source.Value = 1;
                    System.Action handler = () => { };
                    source.Changed += handler;
                    source.Changed -= handler;
                }
            }
            public sealed class Registration<T> : ICallback
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public int Value
                {
                    get { {{(member == "get" ? "kafka.AddKafkaBroker<ExportedSettings<T>>();" : "")}} return 0; }
                    set { {{(member == "set" ? "kafka.AddKafkaBroker<ExportedSettings<T>>();" : "")}} }
                }
                public event System.Action Changed
                {
                    add { {{(member == "add" ? "kafka.AddKafkaBroker<ExportedSettings<T>>();" : "")}} }
                    remove { {{(member == "remove" ? "kafka.AddKafkaBroker<ExportedSettings<T>>();" : "")}} }
                }
            }
            """, "External.Invoke(new Registration<int>(kafka));", "");

    [Theory(DisplayName = "Option generator discovers framework custom formatter callbacks")]
    [InlineData("_ = string.Format(new Registration<int>(kafka), \"{0}\", 42);")]
    [InlineData("_ = string.Create(new Registration<int>(kafka), $\"{42}\");")]
    public void GeneratorShouldDiscoverCustomFormattingCallback(string call)
        => AssertDiscoversGenericHelper(call,
            """
            sealed class Registration<T> : System.IFormatProvider, System.ICustomFormatter
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public object GetFormat(System.Type type) => this;
                public string Format(string format, object value, System.IFormatProvider provider)
                {
                    kafka.AddKafkaBroker<Settings<T>>();
                    return "registered";
                }
            }
            """, "int");

    [Fact(DisplayName = "Option generator discovers framework UTF8 formatting callbacks")]
    public void GeneratorShouldDiscoverUtf8FormattingCallback()
        => AssertDiscoversGenericHelper("System.Span<byte> destination = stackalloc byte[256]; _ = System.Text.Unicode.Utf8.TryWrite(destination, $\"{new Registration<int>(kafka)}\", out _);",
            """
            sealed class Registration<T> : System.IUtf8SpanFormattable
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public bool TryFormat(System.Span<byte> destination, out int written, System.ReadOnlySpan<char> format, System.IFormatProvider provider)
                {
                    kafka.AddKafkaBroker<Settings<T>>();
                    written = 0;
                    return true;
                }
            }
            """, "int");

    [Fact(DisplayName = "Option generator discovers formatting registrations exported by a metadata-only generic helper")]
    public void GeneratorShouldDiscoverReferencedFormattingCallback()
        => AssertReferencedGenericRegistration(false,
            """
            public class Registration<T>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public override string ToString() { kafka.AddKafkaBroker<ExportedSettings<T>>(); return "registered"; }
            }
            """, "_ = $\"{new Registration<int>(kafka)}\";", "");

    [Theory(DisplayName = "Option generator discovers callbacks behind framework ValueTask awaiters")]
    [InlineData(false, "GetResult", false)]
    [InlineData(false, "GetStatus", false)]
    [InlineData(false, "OnCompleted", false)]
    [InlineData(true, "GetResult", false)]
    [InlineData(true, "GetStatus", false)]
    [InlineData(true, "OnCompleted", false)]
    [InlineData(false, "GetResult", true)]
    [InlineData(true, "GetResult", true)]
    public void GeneratorShouldDiscoverValueTaskSource(bool generic, string member, bool throughInterface)
    {
        var contract = generic ? "System.Threading.Tasks.Sources.IValueTaskSource<bool>" : "System.Threading.Tasks.Sources.IValueTaskSource";
        var awaiter = generic ? "_ = await new System.Threading.Tasks.ValueTask<bool>(source, 0);" : "await new System.Threading.Tasks.ValueTask(source, 0);";
        var declaration = throughInterface ? contract : "var";
        AssertDiscoversGenericHelper("_ = Run(kafka);",
            $$"""
            static async System.Threading.Tasks.Task Run(Kafka kafka)
            {
                {{declaration}} source = new Registration<int>(kafka);
                {{awaiter}}
            }
            sealed class Registration<T> : {{contract}}
            {
                private readonly Kafka kafka;
                private bool completed;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public {{(generic ? "bool" : "void")}} GetResult(short token)
                {
                    {{(member == "GetResult" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}}
                    {{(generic ? "return true;" : "")}}
                }
                public System.Threading.Tasks.Sources.ValueTaskSourceStatus GetStatus(short token)
                {
                    {{(member == "GetStatus" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}}
                    return {{(member == "OnCompleted" ? "completed ? System.Threading.Tasks.Sources.ValueTaskSourceStatus.Succeeded : System.Threading.Tasks.Sources.ValueTaskSourceStatus.Pending" : "System.Threading.Tasks.Sources.ValueTaskSourceStatus.Succeeded")}};
                }
                public void OnCompleted(System.Action<object> continuation, object state, short token, System.Threading.Tasks.Sources.ValueTaskSourceOnCompletedFlags flags)
                {
                    completed = true;
                    {{(member == "OnCompleted" ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}}
                    continuation(state);
                }
            }
            """, "int");
    }

    [Theory(DisplayName = "Option generator discovers constrained source callbacks across metadata helpers")]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratorShouldDiscoverConstrainedValueTaskSource(bool generic)
    {
        const string kafka = "PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations.WolverineKafkaConfiguration";
        var contract = generic ? "System.Threading.Tasks.Sources.IValueTaskSource<bool>" : "System.Threading.Tasks.Sources.IValueTaskSource";
        var library = CreateCompilation($$"""
            public static class External
            {
                public static void Complete<TSource>(TSource source) where TSource : {{contract}} => source.GetResult(0);
            }
            """, "ExternalTaskSourceHelper");
        using var stream = new MemoryStream();
        library.Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
        var compilation = CreateCompilation($$"""
            using Kafka = {{kafka}};
            public sealed class Settings<T> : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            public static class Host
            {
                public static void Configure(Kafka kafka) => Forward(new Registration<int>(kafka));
                private static void Forward<TSource>(TSource source) where TSource : {{contract}} => External.Complete(source);
            }
            public sealed class Registration<T> : {{contract}}
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public {{(generic ? "bool" : "void")}} GetResult(short token) { kafka.AddKafkaBroker<Settings<T>>(); {{(generic ? "return true;" : "")}} }
                public System.Threading.Tasks.Sources.ValueTaskSourceStatus GetStatus(short token) => System.Threading.Tasks.Sources.ValueTaskSourceStatus.Succeeded;
                public void OnCompleted(System.Action<object> continuation, object state, short token, System.Threading.Tasks.Sources.ValueTaskSourceOnCompletedFlags flags) => continuation(state);
            }
            """).AddReferences(MetadataReference.CreateFromImage(stream.ToArray()));

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::Settings<int>>");
    }
}
