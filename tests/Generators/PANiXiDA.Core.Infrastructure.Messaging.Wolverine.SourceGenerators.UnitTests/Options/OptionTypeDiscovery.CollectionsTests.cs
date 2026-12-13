namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed partial class OptionTypeDiscoveryTests
{
    [Theory(DisplayName = "Option generator discovers closed options through Add calls in collection expressions")]
    [InlineData("Registration<int> values = [kafka];", "public void Add(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>();", "")]
    [InlineData("Registration<int> values = [..new[] { kafka }];", "public void Add(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>();", "")]
    [InlineData("_ = Values;", "public void Add(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>();", "private static readonly Registration<int> Values = [null!];")]
    [InlineData("Registration<int> values = [kafka];", "", "public static void Add<T>(this Registration<T> values, Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>();")]
    public void GeneratorShouldDiscoverCollectionExpressionAdd(string call, string addMethod, string extra)
        => AssertDiscoversGenericHelper(
            call,
            $$"""
            public sealed class Registration<T> : System.Collections.Generic.IEnumerable<Kafka>
            {
                {{addMethod}}
                public System.Collections.Generic.IEnumerator<Kafka> GetEnumerator() => throw new System.NotSupportedException();
                System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
            }
            {{extra}}
            """,
            "int");

    [Theory(DisplayName = "Option generator discovers closed options through collection expression spreads")]
    [InlineData("System.Action<Kafka>[] callbacks = [..new Registration<int>()]; callbacks[0](kafka);", "sealed class Registration<T> : System.Collections.Generic.IEnumerable<System.Action<Kafka>> { public System.Collections.Generic.IEnumerator<System.Action<Kafka>> GetEnumerator() { yield return kafka => kafka.AddKafkaBroker<Settings<T>>(); } System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }")]
    [InlineData("System.Action<Kafka>[] callbacks = [..new Registration<int>()]; callbacks[0](kafka);", "sealed class Registration<T> : System.Collections.Generic.IEnumerable<System.Action<Kafka>> { System.Collections.Generic.IEnumerator<System.Action<Kafka>> System.Collections.Generic.IEnumerable<System.Action<Kafka>>.GetEnumerator() { yield return kafka => kafka.AddKafkaBroker<Settings<T>>(); } System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => throw new System.NotSupportedException(); }")]
    [InlineData("System.Action<Kafka>[] callbacks = [..new Registration<int>()]; callbacks[0](kafka);", "sealed class Registration<T> { public Enumerator GetEnumerator() => new(); public sealed class Enumerator { public bool MoveNext() => false; public System.Action<Kafka> Current => kafka => kafka.AddKafkaBroker<Settings<T>>(); } }")]
    [InlineData("System.Action<Kafka>[] callbacks = [..new Registration<int>()]; callbacks[0](kafka);", "public sealed class Registration<T>; public static System.Collections.Generic.IEnumerator<System.Action<Kafka>> GetEnumerator<T>(this Registration<T> registration) { yield return kafka => kafka.AddKafkaBroker<Settings<T>>(); }")]
    [InlineData("System.Action<Kafka>[] callbacks = [..new[] { new Registration<int>() }]; callbacks[0](kafka);", "sealed class Registration<T> { public static implicit operator System.Action<Kafka>(Registration<T> _) => kafka => kafka.AddKafkaBroker<Settings<T>>(); }")]
    [InlineData("Callbacks[0](kafka);", "static readonly System.Action<Kafka>[] Callbacks = [..new Registration<int>()]; sealed class Registration<T> { public System.Collections.Generic.IEnumerator<System.Action<Kafka>> GetEnumerator() { yield return kafka => kafka.AddKafkaBroker<Settings<T>>(); } }")]
    public void GeneratorShouldDiscoverCollectionSpread(string call, string helper)
        => AssertDiscoversGenericHelper(call, helper, "int");

    [Fact(DisplayName = "Option generator discovers closed options through a collection expression builder")]
    public void GeneratorShouldDiscoverCollectionBuilder()
        => AssertDiscoversGenericHelper(
            "Registration<int> callbacks = []; foreach (var callback in callbacks) callback(kafka);",
            "[System.Runtime.CompilerServices.CollectionBuilder(typeof(Builder), nameof(Builder.Create))] public sealed class Registration<T>(System.Action<Kafka> callback) { public System.Collections.Generic.IEnumerator<System.Action<Kafka>> GetEnumerator() { yield return callback; } } public static class Builder { public static Registration<T> Create<T>(System.ReadOnlySpan<System.Action<Kafka>> items) => new(kafka => kafka.AddKafkaBroker<Settings<T>>()); }",
            "int");
}
