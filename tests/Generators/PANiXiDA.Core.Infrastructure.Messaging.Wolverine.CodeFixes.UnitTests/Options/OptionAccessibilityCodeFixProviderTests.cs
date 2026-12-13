using Microsoft.CodeAnalysis;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.CodeFixes.UnitTests.Workspace;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.CodeFixes.UnitTests.Options;

public sealed partial class OptionAccessibilityCodeFixProviderTests
{
    private const string OptionHintName = "OptionBindings.g.cs";
    private const string SimpleOptions = "class Owner { private sealed class Settings : KafkaBrokerOption; }";

    [Fact(DisplayName = "The option fix changes only the private token and enables a generated binder")]
    public async Task FixShouldPreserveTriviaAndGenerateBinder()
    {
        using var workspace = new OptionWorkspace();
        var document = workspace.AddDocument("""
            public class Owner
            {
                private /* broker */ sealed class Settings : KafkaBrokerOption;
                private static Settings Create() => new();
            }
            """);
        var original = (await document.GetTextAsync(OptionWorkspace.Token)).ToString();

        var action = (await workspace.ActionsAsync(document)).ShouldHaveSingleItem();
        var updated = await OptionWorkspace.ApplyAsync(action);

        var changed = updated.GetDocument(document.Id)!;
        var text = await changed.GetTextAsync(OptionWorkspace.Token);
        text.ToString().ShouldBe(original.Replace("private /* broker */", "internal /* broker */"));
        (await workspace.GetAllDiagnosticsAsync(changed.Project, OptionWorkspace.Token)).ShouldBeEmpty();
        var generated = (await changed.Project.GetSourceGeneratedDocumentsAsync(OptionWorkspace.Token))
            .Single(item => item.Name == OptionHintName);
        (await generated.GetTextAsync(OptionWorkspace.Token)).ToString().ShouldContain(".Register<global::Owner.Settings>");
        var compilation = await changed.Project.GetCompilationAsync(OptionWorkspace.Token);
        compilation!.GetDiagnostics(OptionWorkspace.Token).ShouldNotContain(error => error.Severity == DiagnosticSeverity.Error);
    }
}
