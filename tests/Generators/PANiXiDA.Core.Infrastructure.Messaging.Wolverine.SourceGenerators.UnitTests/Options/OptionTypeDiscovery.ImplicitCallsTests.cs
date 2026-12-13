namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed partial class OptionTypeDiscoveryTests
{
    [Theory(DisplayName = "Option generator discovers the selected generic interpolated string handler members")]
    [InlineData("kafka.AddKafkaBroker<Settings<T>>();", "", "", "kafka, $\"setup\"")]
    [InlineData("", "kafka.AddKafkaBroker<Settings<T>>();", "", "kafka, $\"setup\"")]
    [InlineData("", "", "kafka.AddKafkaBroker<Settings<TValue>>();", "kafka, $\"setup\" + $\"{42}\"")]
    public void GeneratorShouldDiscoverInterpolatedStringHandler(string constructor, string literal, string formatted, string arguments)
        => AssertDiscoversGenericHelper(
            $"_ = $\"kafka: {{kafka}}\"; Log<string>({arguments});",
            $$"""
            static void Log<T>(Kafka kafka, [System.Runtime.CompilerServices.InterpolatedStringHandlerArgument("kafka")] Registration<T> message) { }
            [System.Runtime.CompilerServices.InterpolatedStringHandler]
            ref struct Registration<T>
            {
                private readonly Kafka target;

                public Registration(int literalLength, int formattedCount, Kafka kafka)
                {
                    target = kafka;
                    {{constructor}}
                }

                public void AppendLiteral(string text) { var kafka = target; {{literal}} }
                public void AppendFormatted<TValue>(TValue value) { var kafka = target; {{formatted}} }
            }
            """,
            formatted.Length == 0 ? "string" : "int");

    [Theory(DisplayName = "Option generator discovers generic pinnable pattern methods")]
    [InlineData("class")]
    [InlineData("struct")]
    public void GeneratorShouldDiscoverPinnableReference(string kind)
        => AssertDiscoversGenericHelper("unsafe { fixed (int* pointer = new Registration<int>(kafka)) { } }",
            $$"""
            {{kind}} Registration<T>
            {
                private readonly Kafka kafka;
                private readonly int[] values;
                public Registration(Kafka kafka) { this.kafka = kafka; values = [0]; }
                public ref int GetPinnableReference() { kafka.AddKafkaBroker<Settings<T>>(); return ref values[0]; }
            }
            """, "int", allowUnsafe: true);

    [Fact(DisplayName = "Option generator discovers a generic pinnable extension method")]
    public void GeneratorShouldDiscoverPinnableExtension()
        => AssertDiscoversGenericHelper("unsafe { fixed (char* text = \"text\") { } int[] values = [0]; fixed (int* first = values, second = new Registration<int>(kafka)) { } }",
            """
            public sealed class Registration<T>
            {
                public Kafka Kafka { get; }
                public int[] Values { get; } = [0];
                public Registration(Kafka kafka) => Kafka = kafka;
            }
            """, "int", allowUnsafe: true, additionalSource: """
            public static class PinnableExtensions
            {
                public static ref int GetPinnableReference<T>(this Setup.Registration<T> registration)
                {
                    registration.Kafka.AddKafkaBroker<Settings<T>>();
                    return ref registration.Values[0];
                }
            }
            """);

    [Theory(DisplayName = "Option generator discovers constructors created through new constrained parameters")]
    [InlineData("class", "new TValue()")]
    [InlineData("class", "new()")]
    [InlineData("struct", "new TValue()")]
    [InlineData("struct", "new()")]
    public void GeneratorShouldDiscoverTypeParameterCreation(string kind, string creation)
        => AssertDiscoversGenericHelper("Create<Registration<int>>().Configure(kafka);",
            $$"""
            static TValue Create<TValue>() where TValue : new() => {{creation}};
            {{kind}} Registration<T>
            {
                public System.Action<Kafka> Configure { get; }
                public Registration(int unused) : this() { }
                public Registration() => Configure = kafka => kafka.AddKafkaBroker<Settings<T>>();
            }
            """, "int");

    [Theory(DisplayName = "Option generator discovers closed options through implicit index members")]
    [InlineData("[^1]", "Length", true)]
    [InlineData("[^1]", "Count", true)]
    [InlineData("?[ ^1 ]", "Length", true)]
    [InlineData("[1..^1]", "Length", true)]
    [InlineData("?[1..^1]", "Count", true)]
    [InlineData("[^1]", "Length", false)]
    [InlineData("?[ ^1 ]", "Count", false)]
    [InlineData("[1..^1]", "Length", false)]
    [InlineData("?[1..^1]", "Length", false)]
    public void GeneratorShouldDiscoverImplicitIndexMembers(string access, string length, bool inLength)
        => AssertDiscoversGenericHelper(
            "_ = new Registration<int>(kafka)" + access + ";",
            $$"""
            sealed class Registration<T>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public int {{length}} { get { {{(inLength ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return 3; } }
                public int this[int index] { get { {{(!inLength ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return 1; } }
                public int Slice(int start, int length) { {{(!inLength ? "kafka.AddKafkaBroker<Settings<T>>();" : "")}} return 1; }
            }
            """,
            "int");

    [Theory(DisplayName = "Option generator discovers closed options through pattern members")]
    [InlineData("if (new Registration<int>() is { Configure: var configure }) configure(kafka);", "sealed class Registration<T> { public System.Action<Kafka> Configure => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("if (new Registration<int>() is ({ Configure: var configure })) configure(kafka);", "sealed class Registration<T> { public System.Action<Kafka> Configure => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("IRegistration registration = new Registration<int>(); if (registration is { Configure: var configure }) configure(kafka);", "interface IRegistration { System.Action<Kafka> Configure { get; } } sealed class Registration<T> : IRegistration { System.Action<Kafka> IRegistration.Configure => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("if (new Wrapper() is { Group.Registration.Configure: var configure }) configure(kafka);", "sealed class Wrapper { public readonly Group<int> Group = new(); } sealed class Group<T> { public Registration<T> Registration => new(); } sealed class Registration<T> { public System.Action<Kafka> Configure => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("if (new Registration<int>() is { Configure: var configure }) configure(kafka);", "sealed class Registration<T> { public readonly System.Action<Kafka> Configure = kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("if (new Registration<int>() is [var configure]) configure(kafka);", "sealed class Registration<T> { public int Length => 1; public System.Action<Kafka> this[int index] => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("if (new Registration<int>() is [1, .. var configure]) configure(kafka);", "sealed class Registration<T> { public int Length => 2; public int this[int index] => 1; public System.Action<Kafka> Slice(int start, int length) => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    public void GeneratorShouldDiscoverPatternMembers(string call, string helper, string argument)
        => AssertDiscoversGenericHelper(call, helper, argument);

    [Theory(DisplayName = "Option generator discovers closed options through translated LINQ queries")]
    [InlineData("from item in new Registration<int>() select item + 1", "sealed class Registration<T> { public System.Action<Kafka> Select(System.Func<int, int> selector) => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("from item in new Registration<int>() where item > 0 select item", "sealed class Registration<T> { public System.Action<Kafka> Where(System.Func<int, bool> predicate) => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("from item in new Registration<int>() select item.ToString()", "public sealed class Registration<T>; public static System.Action<Kafka> Select<T, TResult>(this Registration<T> value, System.Func<T, TResult> selector) => kafka => kafka.AddKafkaBroker<Settings<TResult>>();", "string")]
    public void GeneratorShouldDiscoverQueryMethods(string query, string helper, string argument)
        => AssertDiscoversGenericHelper("var configure = " + query + "; configure(kafka);", helper, argument);
}
