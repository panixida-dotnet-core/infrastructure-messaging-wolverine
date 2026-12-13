using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.OptionBindingGeneratorTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed class GenericTypeBudgetTests
{
    [Theory(DisplayName = "Option generator reports recursively expanding generic model shapes")]
    [InlineData("Node<(int, dynamic)>", "public sealed class Node<T> { public Node<System.Collections.Generic.List<T>>? Next { get; set; } public Node<T[]>? Alternate { get; set; } }")]
    [InlineData("Container<int>.Node", "public sealed class Container<T> { public sealed class Node { public Container<T[]>.Node? Next { get; set; } } }")]
    public void GeneratorShouldDiagnoseExpandingGenericModels(string type, string declaration)
    {
        var compilation = CreateCompilation($$"""
            #nullable enable
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public {{type}}? Value { get; init; }
            }
            {{declaration}}
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldContain(diagnostic => diagnostic.Id == UnsupportedOptionId &&
            diagnostic.GetMessage().Contains("recursive generic model"));
        source.ShouldNotContain(".Register<global::Settings>");
    }

    [Fact(DisplayName = "Option generator binds finite recursive generic models")]
    public void GeneratorShouldBindFiniteGenericModels()
    {
        var compilation = CreateCompilation("""
            #nullable enable
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public Node<Wrapper<Wrapper<int>>>? Value { get; init; }
            }
            public sealed class Node<T>
            {
                public Node<T>? Next { get; set; }
                public Node<string>? Fixed { get; set; }
                public T Value { get; set; } = default!;
            }
            public sealed class Wrapper<T>
            {
                public T Value { get; set; } = default!;
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::Settings>");
    }
}
