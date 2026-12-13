using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.OptionBindingGeneratorTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed partial class OptionTypeDiscoveryTests
{
    [Fact(DisplayName = "Option generator bounds expanding recursion in static field initializers")]
    public void GeneratorShouldBoundGrowingFieldInitializer()
    {
        var compilation = CreateCompilation("""
            using Kafka = PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations.WolverineKafkaConfiguration;
            public sealed class Settings<T> : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            public static class Setup
            {
                public static void Configure(Kafka kafka) => Registration<int>.Configure(kafka);
            }
            public static class Registration<T>
            {
                public static readonly System.Action<Kafka> Configure = kafka =>
                {
                    kafka.AddKafkaBroker<Settings<T>>();
                    _ = Registration<T[]>.Configure;
                };
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::Settings<int>>");
        source.Split(".Register<global::Settings<int", StringSplitOptions.None).Length.ShouldBeLessThanOrEqualTo(65);
    }
}
