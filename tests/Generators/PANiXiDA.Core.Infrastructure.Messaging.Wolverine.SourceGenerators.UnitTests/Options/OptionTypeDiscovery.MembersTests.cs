using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.GenericOptionTemplatesTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed partial class OptionTypeDiscoveryTests
{
    [Theory(DisplayName = "Option generator exports nonpublic constructor templates for metadata activation")]
    [InlineData("private", "")]
    [InlineData("protected", "")]
    [InlineData("internal", "")]
    [InlineData("private", "Kafka ignored")]
    public void GeneratorShouldDiscoverNonpublicMetadataActivation(string accessibility, string parameters)
        => AssertReferencedGenericRegistration(false,
            $$"""
            public class Registration<T>
            {
                public System.Action<Kafka> Configure { get; }
                {{accessibility}} Registration({{parameters}}) { Configure = target => target.AddKafkaBroker<ExportedSettings<T>>(); }
            }
            """,
            parameters.Length == 0
                ? "((Registration<int>)System.Activator.CreateInstance(typeof(Registration<int>), true)).Configure(kafka);"
                : "((Registration<int>)System.Activator.CreateInstance(typeof(Registration<int>), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new object[] { kafka }, null)).Configure(kafka);",
            "");

    [Theory(DisplayName = "Option generator discovers closed field-like event initializers")]
    [InlineData(true, "int")]
    [InlineData(false, "int")]
    [InlineData(true, "global::System.Collections.Generic.List<int>")]
    [InlineData(false, "global::System.Collections.Generic.List<int>")]
    public void GeneratorShouldDiscoverEventInitializer(bool isStatic, string argument)
        => AssertDiscoversGenericHelper(isStatic ? "Registration<int>.Register(kafka);" : "new Registration<int>().Register(kafka);",
            $$"""
            sealed class Registration<T>
            {
                private {{(isStatic ? "static" : "")}} event System.Action<Kafka> Configure = target => target.AddKafkaBroker<Settings<T>>(),
                    Other = target => target.AddKafkaBroker<Settings<System.Collections.Generic.List<T>>>();
                public {{(isStatic ? "static" : "")}} void Register(Kafka kafka) { Configure(kafka); Other(kafka); }
            }
            """, argument);

    [Theory(DisplayName = "Option generator exports closed event initializer registration templates")]
    [InlineData(true)]
    [InlineData(false)]
    public void GeneratorShouldDiscoverReferencedEventInitializer(bool isStatic)
        => AssertReferencedGenericRegistration(false,
            $$"""
            public sealed class Registration<T>
            {
                private {{(isStatic ? "static" : "")}} event System.Action<Kafka> Configure = target => target.AddKafkaBroker<ExportedSettings<T>>();
                public {{(isStatic ? "static" : "")}} void Register(Kafka kafka) => Configure(kafka);
            }
            """, isStatic ? "Registration<int>.Register(kafka);" : "new Registration<int>().Register(kafka);", "");

    [Theory(DisplayName = "Option generator discovers eager field-like event initializer registrations")]
    [InlineData(true, "int")]
    [InlineData(false, "int")]
    [InlineData(true, "global::System.Collections.Generic.List<int>")]
    [InlineData(false, "global::System.Collections.Generic.List<int>")]
    public void GeneratorShouldDiscoverEagerEventInitializer(bool isStatic, string argument)
        => AssertDiscoversGenericHelper(isStatic ? "Registration<int>.Register(kafka);" : "new Registration<int>().Register(kafka);",
            $$"""
            sealed class Registration<T>
            {
                private {{(isStatic ? "static" : "")}} event System.Action<Kafka> Configure = Initialize();
                private {{(isStatic ? "static" : "")}} readonly int marker = 1;
                public {{(isStatic ? "static" : "")}} void Register(Kafka kafka) { _ = marker; }
                private {{(isStatic ? "static" : "")}} void Observe() { _ = Configure; }
                private static System.Action<Kafka> Initialize()
                {
                    ((Kafka)null!).AddKafkaBroker<Settings<T>>();
                    ((Kafka)null!).AddKafkaBroker<Settings<System.Collections.Generic.List<T>>>();
                    return _ => { };
                }
            }
            """, argument);

    [Theory(DisplayName = "Option generator exports eager event initializer registration templates")]
    [InlineData(true)]
    [InlineData(false)]
    public void GeneratorShouldDiscoverReferencedEagerEventInitializer(bool isStatic)
        => AssertReferencedGenericRegistration(false,
            $$"""
            public sealed class Registration<T>
            {
                private {{(isStatic ? "static" : "")}} event System.Action<Kafka> Configure = Initialize();
                private {{(isStatic ? "static" : "")}} readonly int marker = 1;
                public {{(isStatic ? "static" : "")}} void Register(Kafka kafka) { _ = marker; }
                private {{(isStatic ? "static" : "")}} void Observe() { _ = Configure; }
                private static System.Action<Kafka> Initialize() { ((Kafka)null!).AddKafkaBroker<ExportedSettings<T>>(); return _ => { }; }
            }
            """, isStatic ? "Registration<int>.Register(kafka);" : "new Registration<int>().Register(kafka);", "");

    [Theory(DisplayName = "Option generator discovers constructors invoked by framework activation")]
    [InlineData("System.Activator.CreateInstance<Registration<int>>().Configure(kafka);", "class", "public", "")]
    [InlineData("System.Activator.CreateInstance<Registration<int>>().Configure(kafka);", "struct", "public", "")]
    [InlineData("Create<Registration<int>>().Configure(kafka);", "class", "public", "")]
    [InlineData("((Registration<int>)System.Activator.CreateInstance(typeof(Registration<int>))).Configure(kafka);", "class", "public", "")]
    [InlineData("((Registration<int>)System.Activator.CreateInstance(typeof(Registration<int>), true)).Configure(kafka);", "class", "private", "")]
    [InlineData("((Registration<int>)System.Activator.CreateInstance(typeof(Registration<int>), new object[] { kafka })).Configure(kafka);", "class", "public", "Kafka ignored")]
    public void GeneratorShouldDiscoverActivationConstructor(string call, string kind, string accessibility, string parameters)
        => AssertDiscoversGenericHelper(call,
            $$"""
            static T Create<T>() => System.Activator.CreateInstance<T>();
            {{kind}} Registration<T>
            {
                public System.Action<Kafka> Configure;
                {{accessibility}} Registration({{parameters}})
                {
                    Configure = target => target.AddKafkaBroker<Settings<T>>();
                }
            }
            """, "int");

    [Fact(DisplayName = "Option generator discovers activation registrations exported by a metadata-only constructor")]
    public void GeneratorShouldDiscoverReferencedActivationConstructor()
        => AssertReferencedGenericRegistration(false,
            """
            public sealed class Registration<T>
            {
                public readonly System.Action<Kafka> Configure;
                public Registration() { Configure = target => target.AddKafkaBroker<ExportedSettings<T>>(); }
            }
            """, "System.Activator.CreateInstance<Registration<int>>().Configure(kafka);", "");

    [Theory(DisplayName = "Option generator discovers closed options through record copy constructors")]
    [InlineData("_ = new Registration<int>(kafka) with { };", false, false)]
    [InlineData("Clone(new Registration<int>(kafka));", false, false)]
    [InlineData("_ = new Derived<int>(kafka) with { };", true, false)]
    [InlineData("Registration<int> value = new Derived<int>(kafka); _ = value with { };", true, true)]
    [InlineData("Registration<int> value = new Derived<int>(kafka); _ = value with { };", true, false)]
    public void GeneratorShouldDiscoverRecordCopyConstructors(string call, bool derived, bool inDerived)
        => AssertDiscoversGenericHelper(call,
            $$"""
            static void Clone<T>(Registration<T> value) { _ = value with { }; }
            record Registration<T>
            {
                protected Kafka Kafka { get; }
                public Registration(Kafka kafka) => Kafka = kafka;
                protected Registration(Registration<T> other)
                {
                    Kafka = other.Kafka;
                    {{(!inDerived ? "Kafka.AddKafkaBroker<Settings<T>>();" : "")}}
                }
            }
            {{(derived ? "sealed record Derived<T> : Registration<T> { public Derived(Kafka kafka) : base(kafka) { } " +
                (inDerived ? "private Derived(Derived<T> other) : base(other) { Kafka.AddKafkaBroker<Settings<T>>(); }" : "") + " }" : "")}}
            """, "int");
}
