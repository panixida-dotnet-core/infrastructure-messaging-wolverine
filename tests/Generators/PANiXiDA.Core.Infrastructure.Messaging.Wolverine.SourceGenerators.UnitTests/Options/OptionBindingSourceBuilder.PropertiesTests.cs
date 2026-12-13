using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.OptionBindingGeneratorTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed partial class OptionBindingSourceBuilderTests
{
    [Theory(DisplayName = "Option generator compiles multi-segment configuration aliases")]
    [InlineData("nested:value")]
    [InlineData("nested:deeper:value")]
    [InlineData("nested:{0}:value")]
    public void GeneratorShouldResolveNestedAliases(string alias)
    {
        var compilation = CreateCompilation($$"""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                [Microsoft.Extensions.Configuration.ConfigurationKeyName("{{alias}}")]
                public string Value { get; init; }
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain("section.GetSection(\"" + alias[..alias.LastIndexOf(':')] + "\").GetChildren()");
        source.ShouldContain("child.Key, \"value\", global::System.StringComparison.OrdinalIgnoreCase");
    }

    [Fact(DisplayName = "Option generator respects hidden properties and ignores properties that cannot be bound")]
    public void GeneratorShouldRespectPropertyVisibility()
    {
        var compilation = CreateCompilation("""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption
            {
                [System.ComponentModel.Description("Not a configuration key")]
                public new string BootstrapServers { get; set; } = "default";
                public static string StaticValue { get; set; } = "initial";
                public string this[int index] { get => "ignored"; set {} }
                public string WriteOnly { set {} }
                public string PrivateGetter { private get; set; } = "ignored";
                public string ReadOnly => "ignored";
                public string PrivateSetter { get; private set; } = "ignored";
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain("children.TryGetValue(\"BootstrapServers\"");
        source.ShouldContain("global::Settings.@StaticValue =");
        foreach (var ignored in new[] { "WriteOnly", "PrivateGetter" })
        {
            source.ShouldNotContain("option.@" + ignored);
        }
        foreach (var readOnly in new[] { "ReadOnly", "PrivateSetter" })
        {
            source.ShouldContain("children.TryGetValue(\"" + readOnly + "\"");
            source.ShouldNotContain("option.@" + readOnly + " =");
        }
    }

    [Theory(DisplayName = "Option generator compiles complex and init-only properties without changing consumer models")]
    [InlineData("string[]")]
    [InlineData("byte[]")]
    [InlineData("System.Collections.Generic.List<Payload>")]
    [InlineData("System.Collections.Generic.IReadOnlySet<string>")]
    [InlineData("System.Collections.Generic.IReadOnlyDictionary<int, Payload>")]
    [InlineData("Microsoft.Extensions.Configuration.IConfigurationSection")]
    [InlineData("Payload")]
    public void GeneratorShouldCompileComplexProperties(string type)
    {
        var compilation = CreateCompilation($$"""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public {{type}} Value { get; init; }
            }
            public sealed record Payload(string Name, int Count = 2);
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain("UnsafeAccessor");
        source.ShouldNotContain("ConfigurationBinder.Get");
        source.Replace("global::System.Reflection.TargetInvocationException", string.Empty)
            .Replace("global::System.Reflection.AssemblyMetadata", string.Empty).ShouldNotContain("System.Reflection");
    }
}
