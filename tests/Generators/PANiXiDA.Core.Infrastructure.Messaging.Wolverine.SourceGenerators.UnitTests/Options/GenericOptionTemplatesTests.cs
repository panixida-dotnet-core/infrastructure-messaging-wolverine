using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.OptionBindingGeneratorTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed class GenericOptionTemplatesTests
{
    [Theory(DisplayName = "Option generator discovers closed registrations through separately compiled generic helpers")]
    [InlineData(false, "public static class Setup { public static void Register<T>(Kafka kafka) => kafka.AddKafkaBroker<ExportedSettings<T>>(); }", "Setup.Register<int>(kafka);")]
    [InlineData(true, "public static class Setup { public static void Register<T>(Kafka kafka) => kafka.AddKafkaBroker<ExportedSettings<T>>(); }", "Setup.Register<int>(kafka);")]
    [InlineData(false, "public static class Setup<T> { public static void Register(Kafka kafka) => Forward<T>(kafka); private static void Forward<U>(Kafka kafka) => kafka.AddKafkaBroker<ExportedSettings<U>>(); }", "Setup<int>.Register(kafka);")]
    [InlineData(false, "public interface IRegistration { void Configure(Kafka kafka); } public sealed class Registration<T> : IRegistration { public void Configure(Kafka kafka) => kafka.AddKafkaBroker<ExportedSettings<T>>(); }", "IRegistration registration = new Registration<int>(); registration.Configure(kafka);")]
    [InlineData(false, "public interface IRegistration { void Configure(Kafka kafka); } public sealed class Registration<T> : IRegistration { void IRegistration.Configure(Kafka kafka) => kafka.AddKafkaBroker<ExportedSettings<T>>(); }", "IRegistration registration = new Registration<int>(); registration.Configure(kafka);")]
    [InlineData(false, "public abstract class Registration { public abstract void Configure(Kafka kafka); } public sealed class Concrete<T> : Registration { public override void Configure(Kafka kafka) => kafka.AddKafkaBroker<ExportedSettings<T>>(); }", "Registration registration = new Concrete<int>(); registration.Configure(kafka);")]
    [InlineData(false, "public static class Setup<T> { public static readonly System.Action<Kafka> Configure = kafka => kafka.AddKafkaBroker<ExportedSettings<T>>(); }", "Setup<int>.Configure(kafka);")]
    [InlineData(false, "public static class Setup<T> { public static readonly System.Action<Kafka> Configure; static Setup() => Configure = kafka => kafka.AddKafkaBroker<ExportedSettings<T>>(); }", "Setup<int>.Configure(kafka);")]
    [InlineData(false, "public sealed class Setup<T> { public readonly System.Action<Kafka> Configure = kafka => kafka.AddKafkaBroker<ExportedSettings<T>>(); }", "new Setup<int>().Configure(kafka);")]
    [InlineData(false, "public static class Setup<T> { public static System.Action<Kafka> Configure { get; } = kafka => kafka.AddKafkaBroker<ExportedSettings<T>>(); }", "Setup<int>.Configure(kafka);")]
    public void GeneratorShouldDiscoverReferencedGenericRegistration(bool sourceReference, string helper, string call)
        => AssertReferencedGenericRegistration(sourceReference, helper, call, string.Empty);

    [Theory(DisplayName = "Option generator imports registrations from referenced implicit base constructors")]
    [InlineData(false, "public BaseRegistration()")]
    [InlineData(false, "protected BaseRegistration(int optional = 0)")]
    [InlineData(true, "public BaseRegistration()")]
    public void GeneratorShouldDiscoverReferencedBaseConstructor(bool sourceReference, string constructor)
        => AssertReferencedGenericRegistration(sourceReference,
            $$"""
            public class BaseRegistration<T>
            {
                public readonly System.Action<Kafka> Configure;
                {{constructor}} => Configure = kafka => kafka.AddKafkaBroker<ExportedSettings<T>>();
            }
            """,
            "new HostRegistration<int>().Configure(kafka);",
            "public sealed class HostRegistration<T> : BaseRegistration<T>;");

    [Fact(DisplayName = "Option generator imports inherited registrations through a synthesized constructor in a reference")]
    public void GeneratorShouldDiscoverReferencedSynthesizedConstructor()
        => AssertReferencedGenericRegistration(false,
            """
            public class BaseRegistration<T> : RootRegistration<T>;
            public class RootRegistration<T>
            {
                public readonly System.Action<Kafka> Configure;
                protected RootRegistration() => Configure = kafka => kafka.AddKafkaBroker<ExportedSettings<T>>();
            }
            """,
            "new HostRegistration<int>().Configure(kafka);",
            "public sealed class HostRegistration<T> : BaseRegistration<T>;");

    [Theory(DisplayName = "Option generator imports registrations from inherited fields accessible to a consumer")]
    [InlineData("protected")]
    [InlineData("protected internal")]
    public void GeneratorShouldDiscoverReferencedProtectedField(string accessibility)
        => AssertReferencedGenericRegistration(false,
            $$"""
            public class BaseRegistration<T>
            {
                {{accessibility}} static readonly System.Action<Kafka> Configure = kafka => kafka.AddKafkaBroker<ExportedSettings<T>>();
            }
            """,
            "HostRegistration<int>.Register(kafka);",
            """
            public sealed class HostRegistration<T> : BaseRegistration<T>
            {
                public static void Register(Kafka kafka) => Configure(kafka);
            }
            """);

    [Theory(DisplayName = "Option generator imports record copy registrations from reference assemblies")]
    [InlineData(false, "_ = new Registration<int>(kafka) with { };")]
    [InlineData(false, "_ = new Derived<int>(kafka) with { };")]
    [InlineData(false, "Registration<int> value = new Derived<int>(kafka); _ = value with { };")]
    [InlineData(true, "Registration<int> value = new Derived<int>(kafka); _ = value with { };")]
    public void GeneratorShouldDiscoverReferencedRecordCopy(bool sourceReference, string call)
        => AssertReferencedGenericRegistration(sourceReference,
            """
            public record Registration<T>
            {
                protected Kafka Kafka { get; }
                public Registration(Kafka kafka) => Kafka = kafka;
                protected Registration(Registration<T> other)
                {
                    Kafka = other.Kafka;
                    Kafka.AddKafkaBroker<ExportedSettings<T>>();
                }
            }
            public sealed record Derived<T> : Registration<T>
            {
                public Derived(Kafka kafka) : base(kafka) { }
            }
            """, call, string.Empty);

    [Theory(DisplayName = "Option generator exports framework enumeration through generic helpers")]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratorShouldDiscoverReferencedFrameworkEnumeration(bool sourceReference)
        => AssertReferencedGenericRegistration(sourceReference,
            """
            public static class Setup<T>
            {
                public static void Register(Kafka kafka) => System.Linq.Enumerable.First(new Registration<T>())(kafka);
            }
            public sealed class Registration<T> : System.Collections.Generic.IEnumerable<System.Action<Kafka>>
            {
                public System.Collections.Generic.IEnumerator<System.Action<Kafka>> GetEnumerator()
                {
                    yield return kafka => kafka.AddKafkaBroker<ExportedSettings<T>>();
                }
                System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
            }
            """, "Setup<int>.Register(kafka);", string.Empty);

    [Fact(DisplayName = "Option generator exports a private enumerator behind a generic helper")]
    public void GeneratorShouldDiscoverReferencedPrivateEnumerator()
        => AssertReferencedGenericRegistration(false,
            """
            public static class Setup<T>
            {
                public static void Register(Kafka kafka) => System.Linq.Enumerable.First(new Registration<T>())(kafka);
            }
            public sealed class Registration<T> : System.Collections.Generic.IEnumerable<System.Action<Kafka>>
            {
                public System.Collections.Generic.IEnumerator<System.Action<Kafka>> GetEnumerator() => new Enumerator();
                System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
                private sealed class Enumerator : System.Collections.Generic.IEnumerator<System.Action<Kafka>>
                {
                    public System.Action<Kafka> Current => kafka => kafka.AddKafkaBroker<ExportedSettings<T>>();
                    object System.Collections.IEnumerator.Current => Current;
                    public bool MoveNext() => true;
                    public void Reset() { }
                    public void Dispose() { }
                }
            }
            """, "Setup<int>.Register(kafka);", string.Empty);

    internal static void AssertReferencedGenericRegistration(bool sourceReference, string helper, string call, string hostType, string imports = "")
    {
        const string kafka = "PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations.WolverineKafkaConfiguration";
        var referenced = CreateCompilation($$"""
            {{imports}}
            using Kafka = {{kafka}};
            [assembly: System.Reflection.AssemblyMetadata("PANiXiDA.Wolverine.GenericOptionTemplate.v1:ignored", null)]
            [assembly: System.Reflection.AssemblyMetadata(null, "ignored")]
            public sealed class ExportedSettings<T> : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            public record UnrelatedRecord<T>(T Value);
            file static class FileLocalRegistration
            {
                public static void Register<T>(Kafka kafka) => kafka.AddKafkaBroker<ExportedSettings<T>>();
            }
            {{helper}}
            """, "ReferencedGenericRegistrations");
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new OptionBindingGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(referenced, out var generated, out var diagnostics, TestContext.Current.CancellationToken);
        diagnostics.ShouldBeEmpty();
        var exported = driver.GetRunResult().GeneratedTrees.Single().ToString();
        exported.ShouldNotContain("FileLocalRegistration");
        exported.ShouldNotContain("UnrelatedRecord");
        using var stream = new MemoryStream();
        generated.Emit(stream, options: new Microsoft.CodeAnalysis.Emit.EmitOptions(includePrivateMembers: false),
            cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
        MetadataReference reference = sourceReference ? generated.ToMetadataReference() : MetadataReference.CreateFromImage(stream.ToArray());
        var host = CreateCompilation($$"""
            using Kafka = {{kafka}};
            {{hostType}}
            public static class Host { public static void Register({{kafka}} kafka) { {{call}} } }
            """).AddReferences(reference);

        var (source, hostDiagnostics) = Generate(host);

        hostDiagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::ExportedSettings<int>>");
    }
}
