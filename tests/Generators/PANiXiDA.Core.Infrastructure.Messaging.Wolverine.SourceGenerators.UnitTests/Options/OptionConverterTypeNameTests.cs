using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.OptionBindingGeneratorTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed class OptionConverterTypeNameTests
{
    [Theory(DisplayName = "Option generator resolves named and closed generic converters without reflection")]
    [InlineData("\"ValueConverter\"")]
    [InlineData("\"ValueConverter, GeneratedOptionsTest\"")]
    [InlineData("typeof(ValueConverter)")]
    [InlineData("typeof(GenericConverter<string>)")]
    [InlineData("\"GenericConverter`1[[System.String, System.Private.CoreLib]], GeneratedOptionsTest\"")]
    [InlineData("\"GenericConverter`1[System.String], GeneratedOptionsTest\"")]
    [InlineData("\"GenericConverter`1[[System.String, System.Runtime]], GeneratedOptionsTest\"")]
    [InlineData("\"GenericConverter`1[[System.Int32[], mscorlib]], GeneratedOptionsTest\"")]
    [InlineData("\"GenericConverter`1[System.Int32[,]], GeneratedOptionsTest\"")]
    [InlineData("\"GenericConverter`1[System.Collections.Generic.List`1[System.String]], GeneratedOptionsTest\"")]
    [InlineData("\"Outer`1+Converter`1[System.String,System.Int32], GeneratedOptionsTest\"")]
    [InlineData("\"Outer`1+Converter[System.String], GeneratedOptionsTest\"")]
    public void GeneratorShouldResolveCustomConverters(string converter)
    {
        var compilation = CreateCompilation($$"""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public Payload Value { get; init; }
            }
            [System.ComponentModel.TypeConverter({{converter}})]
            public class Payload { public string Name { get; set; } }
            public class ValueConverter : System.ComponentModel.TypeConverter;
            public class GenericConverter<T> : System.ComponentModel.TypeConverter;
            public class Outer<T>
            {
                public class Converter<U> : System.ComponentModel.TypeConverter;
                public class Converter : System.ComponentModel.TypeConverter;
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".CanConvertFrom(typeof(string))");
        source.ShouldNotContain("TypeDescriptor");
    }
}
