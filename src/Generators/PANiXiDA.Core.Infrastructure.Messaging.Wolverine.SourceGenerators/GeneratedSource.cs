using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators;

internal static class GeneratedSource
{
    private const string GeneratorName = WolverineConventions.AdapterAssembly + ".Generators";
    private const string GeneratorVersion = "1.0.0";
    private const string TypeOfKeyword = "typeof";
    private const string OpenParenthesis = "(";
    private const string CloseParenthesis = ")";
    private const string OpenTypeArguments = "<";
    private const string CloseTypeArguments = ">";

    internal const string ArgumentSeparator = ", ";
    internal const char NewLine = '\n';
    internal const string StatementIndent = "        ";
    internal const string EndMethod = "    }\n";
    internal const string EndType = "}\n";
    internal const string Attribute = $"""[global::System.CodeDom.Compiler.GeneratedCode("{GeneratorName}", "{GeneratorVersion}")]""";
    internal const string DisableInitializerWarning = "#pragma warning disable CA2255";
    internal const string InitializeMethod = "Initialize";
    internal const string ModuleInitializer = $$"""
            [global::System.Runtime.CompilerServices.ModuleInitializer]
            internal static void {{InitializeMethod}}()
            {
        """;

    internal const string TrueLiteral = "true";
    internal const string FalseLiteral = "false";
    internal const string NullLiteral = "null";

    internal static string TypeOf(string typeName) => Invoke(TypeOfKeyword, typeName);

    internal static string Invoke(string method, string arguments)
        => method + OpenParenthesis + arguments + CloseParenthesis;

    internal static string TypeArguments(string arguments)
        => OpenTypeArguments + arguments + CloseTypeArguments;
}
