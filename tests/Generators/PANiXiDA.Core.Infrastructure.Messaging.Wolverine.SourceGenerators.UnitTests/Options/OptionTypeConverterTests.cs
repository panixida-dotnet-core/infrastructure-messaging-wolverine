using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.OptionBindingGeneratorTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed class OptionTypeConverterTests
{
    [Theory(DisplayName = "Option generator ignores empty TypeConverter attributes")]
    [InlineData("System.ComponentModel.TypeConverter")]
    [InlineData("System.ComponentModel.TypeConverter(\"\")")]
    public void GeneratorShouldIgnoreEmptyConverterAttributes(string attribute)
    {
        var compilation = CreateCompilation($$"""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public Payload Value { get; init; }
            }
            [{{attribute}}]
            public class Payload { public string Name { get; set; } }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldNotContain(".CanConvertFrom");
    }

    [Theory(DisplayName = "Option generator diagnoses converters that cannot be constructed statically")]
    [InlineData("\"MissingConverter\"", "")]
    [InlineData("\"[\"", "")]
    [InlineData("\"ValueConverter, MissingAssembly\"", "public class ValueConverter : System.ComponentModel.TypeConverter;")]
    [InlineData("\"MissingConverter, GeneratedOptionsTest\"", "")]
    [InlineData("\"ValueConverter[]\"", "public class ValueConverter : System.ComponentModel.TypeConverter;")]
    [InlineData("\"ValueConverter*\"", "public class ValueConverter : System.ComponentModel.TypeConverter;")]
    [InlineData("\"ValueConverter&\"", "public class ValueConverter : System.ComponentModel.TypeConverter;")]
    [InlineData("\"ValueConverter`1\"", "public class ValueConverter<T> : System.ComponentModel.TypeConverter;")]
    [InlineData("\"ValueConverter`1[Missing]\"", "public class ValueConverter<T> : System.ComponentModel.TypeConverter;")]
    [InlineData("\"ValueConverter`1[Missing[]]\"", "public class ValueConverter<T> : System.ComponentModel.TypeConverter;")]
    [InlineData("\"ValueConverter`1[System.Int32[*]]\"", "public class ValueConverter<T> : System.ComponentModel.TypeConverter;")]
    [InlineData("\"ValueConverter`1[System.String,System.Int32]\"", "public class ValueConverter<T> : System.ComponentModel.TypeConverter;")]
    [InlineData("\"ValueConverter`2[System.String]\"", "public class ValueConverter<T, U> : System.ComponentModel.TypeConverter;")]
    [InlineData("\"Outer`2+Converter`1[System.String]\"", "public class Outer<T, U> { public class Converter<V> : System.ComponentModel.TypeConverter; }")]
    [InlineData("typeof(ValueConverter)", "public class ValueConverter;")]
    [InlineData("typeof(ValueConverter)", "public abstract class ValueConverter : System.ComponentModel.TypeConverter;")]
    [InlineData("typeof(ValueConverter<>)", "public class ValueConverter<T> : System.ComponentModel.TypeConverter;")]
    [InlineData("typeof(ValueConverter)", "public class ValueConverter : System.ComponentModel.TypeConverter { private ValueConverter() {} }")]
    [InlineData("typeof(ValueConverter)", "public class ValueConverter(int value) : System.ComponentModel.TypeConverter;")]
    [InlineData("typeof(ValueConverter)", "public class ValueConverter : System.ComponentModel.TypeConverter { public ValueConverter(ref System.Type type) {} }")]
    public void GeneratorShouldDiagnoseUnsupportedConverters(string converter, string declaration)
    {
        var compilation = CreateCompilation($$"""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public Payload Value { get; init; }
            }
            [System.ComponentModel.TypeConverter({{converter}})]
            public class Payload { public string Name { get; set; } }
            {{declaration}}
            """);

        var (_, diagnostics) = Generate(compilation);

        diagnostics.ShouldContain(diagnostic => diagnostic.Id == UnsupportedOptionId && diagnostic.GetMessage().Contains("TypeConverter"));
    }

    [Fact(DisplayName = "Option generator diagnoses private converter types")]
    public void GeneratorShouldDiagnosePrivateConverters()
    {
        var compilation = CreateCompilation("""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public Payload Value { get; init; }
            }
            [System.ComponentModel.TypeConverter(typeof(Payload.Converter))]
            public class Payload
            {
                public string Name { get; set; }
                private class Converter : System.ComponentModel.TypeConverter;
            }
            """);

        var (_, diagnostics) = Generate(compilation);

        diagnostics.ShouldContain(diagnostic => diagnostic.Id == UnsupportedOptionId && diagnostic.GetMessage().Contains("TypeConverter"));
    }
}
