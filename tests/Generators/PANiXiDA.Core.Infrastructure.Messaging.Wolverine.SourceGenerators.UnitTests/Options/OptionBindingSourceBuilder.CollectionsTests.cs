using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.OptionBindingGeneratorTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed partial class OptionBindingSourceBuilderTests
{
    [Theory(DisplayName = "Option generator rejects object collections without traversing unrelated dependency models")]
    [InlineData("System.Collections.Generic.List<int>")]
    [InlineData("System.Collections.Generic.Dictionary<string, int>")]
    public void GeneratorShouldDiagnoseObjectCollections(string type)
    {
        var compilation = CreateCompilation($$"""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public object Value { get; } = new {{type}}();
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldContain(diagnostic => diagnostic.Id == UnsupportedOptionId);
        source.ShouldNotContain("Microsoft.EntityFrameworkCore");
        source.ShouldNotContain(".Register<global::Settings>");
    }

    [Fact(DisplayName = "Option generator treats concrete enumerable-only models as ordinary objects")]
    public void GeneratorShouldCompileEnumerableObjects()
    {
        var compilation = CreateCompilation("""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public EnumerablePayload Value { get; init; }
            }
            public sealed class EnumerablePayload : System.Collections.Generic.IEnumerable<int>
            {
                public string Name { get; init; }
                public System.Collections.Generic.IEnumerator<int> GetEnumerator() => System.Linq.Enumerable.Empty<int>().GetEnumerator();
                System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain("new global::EnumerablePayload()");
        source.ShouldContain("children.TryGetValue(\"Name\"");
    }

    [Theory(DisplayName = "Option generator diagnoses derived collection interfaces instead of emitting invalid assignments")]
    [InlineData("IDictionary<string, int>")]
    [InlineData("IDictionary<System.Guid, int>")]
    [InlineData("IReadOnlyDictionary<string, int>")]
    [InlineData("IList<int>")]
    [InlineData("ICollection<int>")]
    [InlineData("ISet<string>")]
    [InlineData("IReadOnlySet<string>")]
    [InlineData("IEnumerable<int>")]
    public void GeneratorShouldDiagnoseDerivedCollectionInterfaces(string collection)
    {
        var compilation = CreateCompilation($$"""
            using System.Collections.Generic;
            public interface ICustomCollection : {{collection}};
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public ICustomCollection Value { get; init; }
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldContain(diagnostic => diagnostic.Id == UnsupportedOptionId);
        source.ShouldNotContain(".Register<global::Settings>");
    }
}
