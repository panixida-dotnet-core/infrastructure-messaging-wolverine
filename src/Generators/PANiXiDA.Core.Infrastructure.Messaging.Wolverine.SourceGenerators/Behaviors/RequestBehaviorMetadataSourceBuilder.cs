using System.Globalization;
using System.Text;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Behaviors;

internal static class RequestBehaviorMetadataSourceBuilder
{
    private const string BatchPrefix = "InitializeBatch";
    private const string LevelPrefix = "InitializeLevel";
    private const string BatchSuffix = "Batch";
    private const int StatementsPerMethod = 256;

    internal static string Build(IEnumerable<string> registrations)
    {
        var source = new StringBuilder($$"""
            #nullable enable
            #pragma warning disable CA2255

            {{GeneratedSource.Attribute}}
            file static class GeneratedWolverineRequestBehaviors
            {
                [global::System.Runtime.CompilerServices.ModuleInitializer]
                internal static void Initialize()
                {

            """);

        var methods = new StringBuilder();
        var calls = AppendMethods(methods, registrations.Select(registration =>
            RequestBehaviorMetadataNames.QualifiedRegistry + "." + registration), BatchPrefix);
        var level = 0;
        while (calls.Count > StatementsPerMethod)
        {
            calls = AppendMethods(methods, calls, LevelPrefix + level.ToString(CultureInfo.InvariantCulture) + BatchSuffix);
            level++;
        }

        foreach (var call in calls)
        {
            source.Append("        ").Append(call).Append('\n');
        }

        return source
            .Append("    }\n")
            .Append(methods)
            .Append("}\n")
            .ToString();
    }

    private static List<string> AppendMethods(StringBuilder source, IEnumerable<string> statements, string methodPrefix)
    {
        var calls = new List<string>();
        var statementIndex = 0;
        foreach (var statement in statements)
        {
            if (statementIndex % StatementsPerMethod == 0)
            {
                if (statementIndex > 0)
                {
                    source.Append("    }\n");
                }

                var methodName = methodPrefix + calls.Count.ToString(CultureInfo.InvariantCulture);
                calls.Add(methodName + "();");
                source.Append("\n    private static void ").Append(methodName).Append("()\n    {\n");
            }

            source.Append("        ").Append(statement).Append('\n');
            statementIndex++;
        }

        if (statementIndex > 0)
        {
            source.Append("    }\n");
        }

        return calls;
    }
}
