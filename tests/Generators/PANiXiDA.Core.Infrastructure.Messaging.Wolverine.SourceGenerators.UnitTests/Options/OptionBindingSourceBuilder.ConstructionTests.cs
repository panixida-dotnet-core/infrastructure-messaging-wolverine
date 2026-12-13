using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.OptionBindingGeneratorTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed partial class OptionBindingSourceBuilderTests
{
    [Theory(DisplayName = "Option generator compiles scalar and complex constructor parameter checks")]
    [InlineData("int")]
    [InlineData("int?")]
    [InlineData("Point")]
    [InlineData("Point?")]
    [InlineData("Point[]")]
    [InlineData("Point[][]")]
    [InlineData("System.Collections.Generic.IReadOnlyList<char>")]
    [InlineData("Microsoft.Extensions.Configuration.IConfigurationSection")]
    public void GeneratorShouldCompileConstructorParameters(string type)
    {
        var compilation = CreateCompilation($$"""
            public sealed class Settings({{type}} value) : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public {{type}} Value { get; } = value;
            }
            public readonly record struct Point(int X);
            """);

        var (_, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Option generator emits precise decimal defaults in a consuming compilation")]
    public void GeneratorShouldEmitDecimalDefaults()
    {
        var compilation = CreateCompilation("""
            public sealed class Settings(decimal rate = 0.1234567890123456789012345678m)
                : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption
            {
                public decimal Rate { get; } = rate;
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain("0.1234567890123456789012345678m");
    }

    [Fact(DisplayName = "Option generator preserves constraints and nested generic parameter positions in init accessors")]
    public void GeneratorShouldCompileGenericInitAccessors()
    {
        var compilation = CreateCompilation("""
            public class Container<T> where T : unmanaged
            {
                public class Payload<U, V, W> where U : struct where V : notnull where W : class, System.ICloneable, new()
                {
                    public T First { get; init; }
                    public U Second { get; init; }
                    public V Third { get; init; }
                    public W Fourth { get; init; }
                }
            }
            public sealed class Cloneable : System.ICloneable { public object Clone() => new Cloneable(); }
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public Container<int>.Payload<int, string, Cloneable> Value { get; init; }
            }
            """);

        var (_, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Option generator preserves constructor failures, optional nulls and blank configuration aliases")]
    public void GeneratorShouldCompileConstructionBoundaries()
    {
        var compilation = CreateCompilation("""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public MissingProperty Missing { get; init; }
                public RefParameter Reference { get; init; }
                public OptionalPayload Optional { get; init; }
                public ReadOnlyValue ReadOnly { get; }
                public InitializedValue Initialized { get; init; }
                [Microsoft.Extensions.Configuration.ConfigurationKeyName(" ")]
                public string Name { get; init; }
                public System.Collections.Generic.Dictionary<string, Microsoft.Extensions.Configuration.IConfigurationSection> Sections { get; init; }
                public System.Collections.Generic.List<byte[]> Binary { get; init; }
            }
            public class MissingProperty(int missing);
            public class RefParameter { public RefParameter(ref int value) {} public int Value { get; set; } }
            public record OptionalPayload(string Name = null, System.DayOfWeek Day = System.DayOfWeek.Friday);
            public struct ReadOnlyValue { public string Name { get; set; } }
            public struct InitializedValue { public InitializedValue() { Name = "initial"; } public string Name { get; init; } }
            """);

        var (_, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
    }
}
