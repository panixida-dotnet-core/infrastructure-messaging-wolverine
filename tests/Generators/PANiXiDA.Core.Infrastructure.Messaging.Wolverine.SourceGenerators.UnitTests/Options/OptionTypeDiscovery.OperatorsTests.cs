using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.GenericOptionTemplatesTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed partial class OptionTypeDiscoveryTests
{
    [Theory(DisplayName = "Option generator discovers generic operator true in boolean conditions")]
    [InlineData("if (new Registration<int>(kafka)) { }")]
    [InlineData("while ((new Registration<int>(kafka))) { break; }")]
    [InlineData("do { } while (new Registration<int>(kafka));")]
    [InlineData("for (; new Registration<int>(kafka);) { break; }")]
    [InlineData("_ = new Registration<int>(kafka) ? 1 : 0;")]
    [InlineData("try { } catch (System.Exception) when (new Registration<int>(kafka)) { }")]
    [InlineData("_ = 0 switch { 0 when new Registration<int>(kafka) => true, _ => false };")]
    [InlineData("switch (42) { case int _ when new Registration<int>(kafka): break; }")]
    public void GeneratorShouldDiscoverTruthOperators(string call)
        => AssertDiscoversGenericHelper(
            call,
            """
            sealed class Registration<T>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public static bool operator true(Registration<T> value)
                {
                    value.kafka.AddKafkaBroker<Settings<T>>();
                    return true;
                }
                public static bool operator false(Registration<T> value) => false;
            }
            """,
            "int");

    [Theory(DisplayName = "Option generator discovers generic operators used only for short circuiting")]
    [InlineData("&&", "false")]
    [InlineData("||", "true")]
    public void GeneratorShouldDiscoverShortCircuitOperators(string operation, string truthOperator)
        => AssertDiscoversGenericHelper(
            $"using var left = new Registration<int>(kafka); _ = left {operation} new Registration<int>(kafka);",
            $$"""
            sealed class Registration<T> : System.IDisposable
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public void Dispose() { }
                public static Registration<T> operator &(Registration<T> left, Registration<T> right) => left;
                public static Registration<T> operator |(Registration<T> left, Registration<T> right) => left;
                public static bool operator true(Registration<T> value) => {{(truthOperator == "true" ? "Register(value)" : "false")}};
                public static bool operator false(Registration<T> value) => {{(truthOperator == "false" ? "Register(value)" : "false")}};
                private static bool Register(Registration<T> value)
                {
                    value.kafka.AddKafkaBroker<Settings<T>>();
                    return true;
                }
            }
            """,
            "int");

    [Theory(DisplayName = "Option generator discovers selected tuple element comparison operators")]
    [InlineData("_ = (new Registration<int>(kafka), 0) == (new Registration<int>(kafka), 0);", "class", "==")]
    [InlineData("_ = (new Registration<int>(kafka), 0) != (new Registration<int>(kafka), 0);", "class", "!=")]
    [InlineData("_ = ((new Registration<int>(kafka), 0), 1) == ((new Registration<int>(kafka), 0), 1);", "class", "==")]
    [InlineData("_ = ((new Registration<int>(kafka), 0), 1) != ((new Registration<int>(kafka), 0), 1);", "struct", "!=")]
    [InlineData("_ = ((Registration<int>?)new Registration<int>(kafka), 0) == ((Registration<int>?)new Registration<int>(kafka), 0);", "struct", "==")]
    [InlineData("_ = ((Registration<int>?)new Registration<int>(kafka), 0) != ((Registration<int>?)new Registration<int>(kafka), 0);", "struct", "!=")]
    [InlineData("_ = ((Registration<int>, int)?)(new Registration<int>(kafka), 0) == ((Registration<int>, int)?)(new Registration<int>(kafka), 0);", "struct", "==")]
    [InlineData("_ = ((Registration<int>, int)?)(new Registration<int>(kafka), 0) != ((Registration<int>, int)?)(new Registration<int>(kafka), 0);", "struct", "!=")]
    [InlineData("var left = (item: new Registration<int>(kafka), number: 0); var right = (item: new Registration<int>(kafka), number: 0); _ = (left) == (right);", "class", "==")]
    [InlineData("var left = (0, 1, 2, 3, 4, 5, 6, new Registration<int>(kafka)); var right = (0, 1, 2, 3, 4, 5, 6, new Registration<int>(kafka)); _ = left == right;", "class", "==")]
    [InlineData("_ = (new Registration<int>(kafka), 0) == (null, 0);", "class", "==")]
    public void GeneratorShouldDiscoverTupleComparison(string call, string kind, string operation)
        => AssertDiscoversGenericHelper(call, TupleComparisonHelper(kind, operation), "int");

    [Fact(DisplayName = "Option generator discovers tuple comparisons in generic field initializers")]
    public void GeneratorShouldDiscoverFieldTupleComparison()
        => AssertDiscoversGenericHelper("_ = Values<int>.Result;",
            TupleComparisonHelper("class", "==") + "class Values<T> { public static readonly bool Result = (new Registration<T>((Kafka)null!), 0) == (new Registration<T>((Kafka)null!), 0); }", "int");

    [Theory(DisplayName = "Option generator discovers metadata-only tuple comparison registrations")]
    [InlineData("==")]
    [InlineData("!=")]
    public void GeneratorShouldDiscoverReferencedTupleComparison(string operation)
        => AssertReferencedGenericRegistration(false,
            TupleComparisonHelper("class", operation).Replace("Settings<", "ExportedSettings<", StringComparison.Ordinal),
            "_ = (new Registration<int>(kafka), 0) " + operation + " (new Registration<int>(kafka), 0);", "");

    [Fact(DisplayName = "Option generator preserves tuple element constants during overload resolution")]
    public void GeneratorShouldDiscoverConstantTupleComparison()
        => AssertDiscoversGenericHelper("_ = (new Registration<int>(kafka), 0) == (1, 0);",
            """
            sealed class Registration<T>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public static bool operator ==(Registration<T> left, byte right) { left.kafka.AddKafkaBroker<Settings<T>>(); return true; }
                public static bool operator !=(Registration<T> left, byte right) => false;
                public override bool Equals(object value) => false;
                public override int GetHashCode() => 0;
            }
            """, "int");

    [Theory(DisplayName = "Option generator discovers tuple elements compared against a tuple value")]
    [InlineData("_ = ((1, 2), 0) == (new Registration<int>(kafka), 0);")]
    [InlineData("_ = (new Registration<int>(kafka), 0) == ((1, 2), 0);")]
    public void GeneratorShouldDiscoverMixedTupleComparison(string call)
        => AssertDiscoversGenericHelper(call,
            """
            sealed class Registration<T>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public static bool operator ==((int, int) left, Registration<T> right) { right.kafka.AddKafkaBroker<Settings<T>>(); return true; }
                public static bool operator !=((int, int) left, Registration<T> right) => false;
                public static bool operator ==(Registration<T> left, (int, int) right) { left.kafka.AddKafkaBroker<Settings<T>>(); return true; }
                public static bool operator !=(Registration<T> left, (int, int) right) => false;
                public override bool Equals(object value) => false;
                public override int GetHashCode() => 0;
            }
            """, "int");

    [Theory(DisplayName = "Option generator discovers implicit boolean tests of tuple comparison results")]
    [InlineData("==", false)]
    [InlineData("!=", false)]
    [InlineData("==", true)]
    public void GeneratorShouldDiscoverTruthTupleComparison(string operation, bool conversion)
        => AssertDiscoversGenericHelper("_ = (new Registration<int>(kafka), 0) " + operation + " (new Registration<int>(kafka), 0);",
            $$"""
            sealed class Registration<T>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public static Truth<T> operator ==(Registration<T> left, Registration<T> right) => new(left.kafka);
                public static Truth<T> operator !=(Registration<T> left, Registration<T> right) => new(left.kafka);
                public override bool Equals(object value) => false;
                public override int GetHashCode() => 0;
            }
            struct Truth<T>
            {
                private readonly Kafka kafka;
                public Truth(Kafka kafka) => this.kafka = kafka;
                {{(conversion ? "public static implicit operator bool(Truth<T> value) { value.kafka.AddKafkaBroker<Settings<T>>(); return true; }" :
                    "public static bool operator true(Truth<T> value) { " + (operation == "!=" ? "value.kafka.AddKafkaBroker<Settings<T>>();" : "") + " return true; } public static bool operator false(Truth<T> value) { " + (operation == "==" ? "value.kafka.AddKafkaBroker<Settings<T>>();" : "") + " return false; }")}}
            }
            """, "int");

    [Fact(DisplayName = "Option generator discovers inherited tuple result truth operators")]
    public void GeneratorShouldDiscoverInheritedTruthTupleComparison()
        => AssertDiscoversGenericHelper("_ = (new Registration<int>(kafka), 0) == (new Registration<int>(kafka), 0);",
            """
            sealed class Registration<T>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public static Truth<T> operator ==(Registration<T> left, Registration<T> right) => new(left.kafka);
                public static Truth<T> operator !=(Registration<T> left, Registration<T> right) => new(left.kafka);
                public override bool Equals(object value) => false;
                public override int GetHashCode() => 0;
            }
            sealed class Truth<T>(Kafka kafka) : TruthBase<T>(kafka), System.ICloneable
            {
                public object Clone() => this;
            }
            class TruthBase<T>(Kafka kafka)
            {
                private readonly Kafka target = kafka;
                public static bool operator true(TruthBase<T> value) => true;
                public static bool operator false(TruthBase<T> value) { value.target.AddKafkaBroker<Settings<T>>(); return false; }
            }
            """, "int");

    private static string TupleComparisonHelper(string kind, string operation)
        => $$"""
            public {{kind}} Registration<T>
            {
                private readonly Kafka kafka;
                public Registration(Kafka kafka) => this.kafka = kafka;
                public static bool operator ==(Registration<T> left, Registration<T> right) { {{(operation == "==" ? "left.kafka.AddKafkaBroker<Settings<T>>();" : "")}} return true; }
                public static bool operator !=(Registration<T> left, Registration<T> right) { {{(operation == "!=" ? "left.kafka.AddKafkaBroker<Settings<T>>();" : "")}} return false; }
                public override bool Equals(object value) => false;
                public override int GetHashCode() => 0;
            }
            """;
}
