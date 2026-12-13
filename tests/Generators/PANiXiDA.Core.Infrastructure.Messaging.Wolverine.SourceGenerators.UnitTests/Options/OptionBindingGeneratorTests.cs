using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.UnitTests.Configurations;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed class OptionBindingGeneratorTests
{
    internal const string UnsupportedOptionId = "PWOLVERINE101";
    private const string GeneratedAssembly = "GeneratedOptionsTest";
    private const string MissingRuntimeAssembly = "WithoutRuntime";
    private const string ReferencedAssembly = "ReferencedOptions";

    private const string DiagnosticCategory = "PWolverine";
    private const string MissingArgumentId = "CS7036";

    private const string BinderKey = "PANiXiDA.Wolverine.GeneratedOptionBinder";
    private const string ComplexOptionsName = "global::PANiXiDA.Core.Infrastructure.Messaging.Wolverine.UnitTests.Configurations.ComplexOptionBindingTests.ComplexOptions";

    private static readonly CSharpCompilation CompilationTemplate = CSharpCompilation.Create(
        GeneratedAssembly,
        references: ((string)AppContext.GetData(TestMetadataNames.TrustedPlatformAssemblies)!).Split(Path.PathSeparator)
            .Where(path => path != typeof(ComplexOptionBindingTests).Assembly.Location)
            .Select(path => MetadataReference.CreateFromFile(path)),
        options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    [Fact(DisplayName = "Option generator emits direct constructor and property calls for derived options")]
    public void GeneratorShouldBindInheritedAndCustomProperties()
    {
        var compilation = CreateCompilation("""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                [Microsoft.Extensions.Configuration.ConfigurationKeyName("retry-count")]
                public int RetryCount { get; set; }
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::Settings>");
        source.ShouldContain("new global::Settings()");
        source.ShouldContain("children.TryGetValue(\"retry-count\"");
        source.ShouldContain("option.@RetryCount =");
        source.ShouldContain("KafkaConsumerOption)option).@AutoOffsetReset =");
        source.ShouldContain("KafkaConsumerOption)option).@AutoOffsetResetDuration =");
        source.ShouldNotContain("ConfigurationBinder");
        source.ShouldNotContain("Activator");
    }

    [Theory(DisplayName = "Option generator discovers option types from referenced assemblies")]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratorShouldDiscoverReferencedOptions(bool sourceReference)
    {
        var referenced = CreateCompilation("""
            public sealed class ReferencedSettings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            internal sealed class HiddenSettings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            """, ReferencedAssembly);
        using var stream = new MemoryStream();
        referenced.Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
        MetadataReference reference = sourceReference ? referenced.ToMetadataReference() : MetadataReference.CreateFromImage(stream.ToArray());
        var compilation = CreateCompilation(string.Empty).AddReferences(reference);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::ReferencedSettings>");
        source.ShouldNotContain(".Register<global::HiddenSettings>");
    }

    [Theory(DisplayName = "Option generator reuses binders from the options assembly without revalidating internal converters")]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratorShouldReuseReferencedBinders(bool sourceReference)
    {
        var referenced = CreateCompilation("""
            [System.ComponentModel.TypeConverter(typeof(InternalConverter))]
            public sealed class ReferencedSettings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            internal sealed class InternalConverter : System.ComponentModel.TypeConverter;
            public sealed class GenericSettings<T> : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption
            {
                public T Value { get; set; }
            }
            public static class Setup { public static GenericSettings<int> Create() => new(); }
            """, "ReferencedGeneratedOptions");
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new OptionBindingGenerator());
        driver.RunGeneratorsAndUpdateCompilation(referenced, out var generated, out var ownerDiagnostics, TestContext.Current.CancellationToken);
        ownerDiagnostics.ShouldBeEmpty();
        using var stream = new MemoryStream();
        generated.Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
        MetadataReference reference = sourceReference ? generated.ToMetadataReference() : MetadataReference.CreateFromImage(stream.ToArray());
        var compilation = CreateCompilation("""
            public static class Consumer
            {
                public static GenericSettings<int> Existing() => new();
                public static GenericSettings<string> New() => new();
            }
            """).AddReferences(reference);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldNotContain(".Register<global::ReferencedSettings>");
        source.ShouldNotContain(".Register<global::GenericSettings<int>>");
        source.ShouldContain(".Register<global::GenericSettings<string>>");
    }

    [Theory(DisplayName = "Option generator diagnoses open model types and polymorphic collection values")]
    [InlineData("object")]
    [InlineData("dynamic")]
    [InlineData("ISettings")]
    [InlineData("BaseSettings")]
    [InlineData("System.Collections.Frozen.FrozenSet<int>")]
    [InlineData("System.Collections.Generic.List<object>")]
    [InlineData("System.Collections.Generic.Dictionary<string, object>")]
    [InlineData("System.Collections.Generic.List<ISettings>")]
    public void GeneratorShouldDiagnosePolymorphicModels(string type)
    {
        var compilation = CreateCompilation($$"""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public {{type}} Value { get; init; }
            }
            public interface ISettings;
            public abstract class BaseSettings;
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldContain(diagnostic => diagnostic.Id == UnsupportedOptionId &&
            diagnostic.GetMessage().Contains("concrete configuration model"));
        source.ShouldNotContain(".Register<global::Settings>");
    }

    [Fact(DisplayName = "Option generator diagnoses unsupported model interfaces in referenced options")]
    public void GeneratorShouldDiagnoseReferencedPolymorphicModels()
    {
        var referenced = CreateCompilation("""
            public interface ISettings;
            public sealed class Implementation : ISettings
            {
                public string Extra { get; init; }
            }
            public sealed class ReferencedOptions : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public ISettings Value { get; } = new Implementation();
            }
            """, "ReferencedRuntimeTypes");
        using var stream = new MemoryStream();
        referenced.Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success.ShouldBeTrue();
        var compilation = CreateCompilation("file sealed class LocalImplementation : ISettings;")
            .AddReferences(MetadataReference.CreateFromImage(stream.ToArray()));

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldContain(diagnostic => diagnostic.Id == UnsupportedOptionId);
        source.ShouldNotContain("typeof(global::Implementation)");
        source.ShouldNotContain("option.@Extra");
        source.ShouldNotContain("typeof(global::LocalImplementation)");
    }

    [Fact(DisplayName = "Option generator binds closed generic options used by existing registration calls")]
    public void GeneratorShouldDiscoverClosedGenericOptions()
    {
        var compilation = CreateCompilation("""
            public sealed class Settings<T> : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            public abstract class AbstractSettings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            public static class Setup
            {
                public static void Configure(PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations.WolverineKafkaConfiguration kafka)
                {
                    kafka.AddKafkaBroker<Settings<int>>();
                    kafka.AddKafkaBroker<Settings<int>>();
                    kafka.AddKafkaBroker<Settings<int[]>>();
                    Ignore<AbstractSettings>();
                }
                internal static void Ignore<T>() {}
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::Settings<int>>");
        source.Split(".Register<global::Settings<int>>").Length.ShouldBe(2);
        source.ShouldContain(".Register<global::Settings<int[]>>");
        source.ShouldNotContain(".Register<global::AbstractSettings>");
    }

    [Fact(DisplayName = "Option generator does not emit open containing types from generic registration helpers")]
    public void GeneratorShouldSkipOpenContainingTypes()
    {
        var compilation = CreateCompilation("""
            public class Container<T>
            {
                public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
                public static void Configure(PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations.WolverineKafkaConfiguration kafka)
                    => kafka.AddKafkaBroker<Settings>();
            }
            public static class Setup
            {
                public static void Configure(PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations.WolverineKafkaConfiguration kafka)
                    => kafka.AddKafkaBroker<Container<int>.Settings>();
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::Container<int>.Settings>");
        source.ShouldNotContain(".Register<global::Container<T>.Settings>");
    }

    [Theory(DisplayName = "Option generator reports inaccessible types")]
    [InlineData("public class Container { private sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption {} }")]
    [InlineData("file sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;")]
    public void GeneratorShouldReportUnsupportedOptions(string source)
    {
        var (_, diagnostics) = Generate(CreateCompilation(source));

        var diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe(UnsupportedOptionId);
        diagnostic.Descriptor.Category.ShouldBe(DiagnosticCategory);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Error);
    }

    [Fact(DisplayName = "Option generator skips compilations without the runtime registry")]
    public void GeneratorShouldSkipMissingRuntime()
    {
        var compilation = CSharpCompilation.Create(MissingRuntimeAssembly);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new OptionBindingGenerator());

        var result = driver.RunGenerators(compilation, TestContext.Current.CancellationToken).GetRunResult();

        result.Diagnostics.ShouldBeEmpty();
        result.GeneratedTrees.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Option generator reuses binders for complex models declared in a referenced assembly")]
    public void GeneratorShouldReuseReferencedComplexModels()
    {
        var compilation = CreateCompilation(string.Empty)
            .AddReferences(MetadataReference.CreateFromFile(typeof(ComplexOptionBindingTests).Assembly.Location));

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        typeof(ComplexOptionBindingTests).Assembly.GetCustomAttributesData().ShouldContain(attribute =>
            attribute.AttributeType == typeof(System.Reflection.AssemblyMetadataAttribute) &&
            (string?)attribute.ConstructorArguments[0].Value == BinderKey &&
            (string?)attribute.ConstructorArguments[1].Value == ComplexOptionsName);
        source.ShouldNotContain("ComplexOptionBindingTests.ComplexOptions");
        source.ShouldNotContain("ComplexOptionBindingTests.GenericOptions");
    }

    [Theory(DisplayName = "Option generator composes referenced models inside consumer options")]
    [InlineData("ComplexOptionBindingTests.ComplexOptions")]
    [InlineData("ComplexOptionBindingTests.GenericOptions")]
    [InlineData("ComplexOptionBindingTests.CollectionOptions")]
    [InlineData("ComplexOptionBindingTests.ExistingInstanceOptions")]
    [InlineData("OptionBindingCompatibilityTests.ConverterOptions")]
    [InlineData("OptionBindingCompatibilityTests.StructOptions")]
    [InlineData("OptionBindingFailureTests.RestrictedOptions")]
    [InlineData("OptionBindingFailureTests.IntegerDictionaryOptions")]
    [InlineData("OptionBindingReadOnlyTests.ScalarOptions")]
    [InlineData("OptionBindingReadOnlyTests.DictionaryOptions")]
    [InlineData("OptionBindingScalarChildrenTests.DictionaryOptions")]
    [InlineData("OptionBindingLeafTests.StaticOptions")]
    [InlineData("OptionBindingLeafTests.NullSetterOptions")]
    [InlineData("OptionBindingEdgeTests.NullConversionOptions")]
    [InlineData("OptionBindingEdgeTests.RequiredOptions")]
    [InlineData("OptionBindingEdgeTests.OptionalOptions")]
    [InlineData("OptionBindingEdgeTests.ValueOptions<OptionBindingEdgeTests.NullNumber[]>")]
    [InlineData("OptionBindingEdgeTests.ThrowingGetterOptions<int[]>")]
    [InlineData("OptionBindingEdgeTests.ThrowingGetterOptions<byte[]>")]
    [InlineData("OptionBindingEdgeTests.ThrowingGetterOptions<System.Collections.Generic.IReadOnlyList<int>>")]
    [InlineData("OptionBindingLeafTests.ValueOptions<System.Collections.Generic.List<OptionBindingLeafTests.RequiredStruct>>")]
    [InlineData("OptionBindingLeafTests.ValueOptions<System.Collections.Generic.List<OptionBindingLeafTests.OptionalStruct>>")]
    [InlineData("OptionBindingLeafTests.ValueOptions<System.Collections.Generic.List<OptionBindingLeafTests.DefaultStruct>>")]
    [InlineData("PolymorphicOptionBindingTests.ConcreteOptions")]
    public void GeneratorShouldComposeReferencedModels(string model)
    {
        var compilation = CreateCompilation($$"""
            using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.UnitTests.Configurations;
            public sealed class ConsumerOptions : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public {{model}} Value { get; init; }
            }
            """).AddReferences(MetadataReference.CreateFromFile(typeof(ComplexOptionBindingTests).Assembly.Location));

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::ConsumerOptions>");
        source.ShouldContain(model.Split('<')[0]);
    }

    [Fact(DisplayName = "Option generator tolerates incomplete assembly metadata while the compiler reports its error")]
    public void GeneratorShouldHandleIncompleteAssemblyMetadata()
    {
        var compilation = CreateCompilation("""
            [assembly: System.Reflection.AssemblyMetadata("PANiXiDA.Wolverine.GeneratedOptionBinder")]
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption;
            """);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new OptionBindingGenerator());

        var result = driver.RunGenerators(compilation, TestContext.Current.CancellationToken).GetRunResult();

        compilation.GetDiagnostics(TestContext.Current.CancellationToken).ShouldContain(diagnostic => diagnostic.Id == MissingArgumentId);
        result.Diagnostics.ShouldBeEmpty();
        result.GeneratedTrees.Single().ToString().ShouldContain(".Register<global::Settings>");
    }

    internal static CSharpCompilation CreateCompilation(string source, string name = GeneratedAssembly)
        => CompilationTemplate.WithAssemblyName(name).AddSyntaxTrees(CSharpSyntaxTree.ParseText(source));

    internal static (string Source, Diagnostic[] Diagnostics) Generate(CSharpCompilation compilation)
    {
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new OptionBindingGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        return (string.Join(TestMetadataNames.SourceSeparator, driver.GetRunResult().GeneratedTrees.Select(tree => tree.ToString())), diagnostics.ToArray());
    }
}
