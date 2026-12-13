using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.OptionBindingGeneratorTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed partial class OptionBindingSourceBuilderTests
{
    [Fact(DisplayName = "Option generator reports unsupported members instead of silently dropping configuration")]
    public void GeneratorShouldReportUnsupportedMembers()
    {
        var compilation = CreateCompilation("""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption
            {
                public int[,] Extra { get; set; } = new int[1, 1];
            }
            """);

        var (_, diagnostics) = Generate(compilation);

        diagnostics.ShouldContain(diagnostic => diagnostic.Id == UnsupportedOptionId && diagnostic.GetMessage().Contains("one-dimensional"));
    }

    [Theory(DisplayName = "Option generator diagnoses unsupported property shapes without emitting invalid binders")]
    [InlineData("System.Span<int>")]
    [InlineData("int*")]
    [InlineData("System.Linq.IQueryable<int>")]
    public void GeneratorShouldDiagnoseUnsupportedPropertyShapes(string type)
    {
        var compilation = CreateCompilation($$"""
            public unsafe sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                public {{type}} Value { get => default; set { } }
            }
            """).WithOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

        var (_, diagnostics) = Generate(compilation);

        diagnostics.ShouldContain(diagnostic => diagnostic.Id == UnsupportedOptionId);
    }

    [Fact(DisplayName = "Option generator handles inaccessible member types in incomplete consumer code")]
    public void GeneratorShouldDiagnoseInaccessiblePropertyTypes()
    {
        var compilation = CreateCompilation("""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaConsumerOption
            {
                private sealed class Hidden;
                public Hidden Value { get; init; }
            }
            """);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new OptionBindingGenerator());

        var result = driver.RunGenerators(compilation, TestContext.Current.CancellationToken).GetRunResult();

        result.Diagnostics.ShouldContain(diagnostic => diagnostic.Id == UnsupportedOptionId);
        result.Results.ShouldAllBe(item => item.Exception == null);
    }
}
