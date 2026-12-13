using System.Globalization;
using System.Text;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Behaviors;

internal static class RequestBehaviorMetadataSourceBuilder
{
    private const string BatchPrefix = "InitializeBatch";
    private const string LevelPrefix = "InitializeLevel";
    private const string BatchSuffix = "Batch";
    private const int StatementsPerMethod = 256;

    private const string RegistryPrefix = RequestBehaviorMetadataNames.QualifiedRegistry + ".";
    private const string TypeArrayPrefix = "new global::System.Type[] { ";
    private const string TypeArraySuffix = " }";
    private const char StatementEnd = ';';
    private const string EmptyCall = "();";
    private const string BatchMethod = "\n    private static void {0}()\n    {{\n";
    private const string Header = $$"""
        #nullable enable
        {{GeneratedSource.DisableInitializerWarning}}

        {{GeneratedSource.Attribute}}
        file static class GeneratedWolverineRequestBehaviors
        {
        {{GeneratedSource.ModuleInitializer}}

        """;

    internal static string Call(string method, params string?[] arguments)
    {
        var supplied = arguments.Where(argument => argument is not null);
        return GeneratedSource.Invoke(method, string.Join(GeneratedSource.ArgumentSeparator, supplied)) + StatementEnd;
    }

    internal static string TypeArray(IEnumerable<string> types)
        => TypeArrayPrefix + string.Join(GeneratedSource.ArgumentSeparator, types) + TypeArraySuffix;

    internal static string Build(IEnumerable<string> registrations)
    {
        var source = new StringBuilder(Header);
        var methods = new StringBuilder();
        var calls = AppendMethods(methods, registrations.Select(registration =>
            RegistryPrefix + registration), BatchPrefix);
        var level = 0;
        while (calls.Count > StatementsPerMethod)
        {
            calls = AppendMethods(methods, calls, LevelPrefix + level.ToString(CultureInfo.InvariantCulture) + BatchSuffix);
            level++;
        }

        foreach (var call in calls)
        {
            source.Append(GeneratedSource.StatementIndent).Append(call).Append(GeneratedSource.NewLine);
        }

        return source
            .Append(GeneratedSource.EndMethod)
            .Append(methods)
            .Append(GeneratedSource.EndType)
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
                    source.Append(GeneratedSource.EndMethod);
                }

                var methodName = methodPrefix + calls.Count.ToString(CultureInfo.InvariantCulture);
                calls.Add(methodName + EmptyCall);
                source.AppendFormat(CultureInfo.InvariantCulture, BatchMethod, methodName);
            }

            source.Append(GeneratedSource.StatementIndent).Append(statement).Append(GeneratedSource.NewLine);
            statementIndex++;
        }

        if (statementIndex > 0)
        {
            source.Append(GeneratedSource.EndMethod);
        }

        return calls;
    }
}
