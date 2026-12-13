using Microsoft.CodeAnalysis;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.CodeFixes.UnitTests.Workspace;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.CodeFixes.UnitTests.Options;

public sealed partial class OptionAccessibilityCodeFixProviderTests
{
    [Theory(DisplayName = "The option fix skips declarations outside its accessibility contract")]
    [InlineData("file class Settings : KafkaBrokerOption;")]
    [InlineData("class Owner { class Settings : KafkaBrokerOption; }")]
    [InlineData("class Owner { private protected class Settings : KafkaBrokerOption; }")]
    [InlineData("class Owner { private class Hidden { private class Settings : KafkaBrokerOption; } }")]
    [InlineData("class Owner { private partial class Settings : KafkaBrokerOption; partial class Settings; }")]
    [InlineData("class Owner { private class Settings : KafkaBrokerOption { public object Payload { get; set; } } }")]
    [InlineData("class Owner { internal class Settings : KafkaBrokerOption { public object Payload { get; set; } } }")]
    public async Task FixShouldSkipUnsupportedOptions(string code)
    {
        using var workspace = new OptionWorkspace();
        var document = workspace.AddDocument(code);

        var actions = await workspace.ActionsAsync(document);

        actions.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Widening an option class must not expose a less accessible return type")]
    public async Task FixShouldSkipInconsistentAccessibility()
    {
        using var workspace = new OptionWorkspace();
        var document = workspace.AddDocument("""
            class Owner
            {
                private class Settings : KafkaBrokerOption
                {
                    public Hidden Create() => new();
                }

                private class Hidden;
            }
            """);

        var actions = await workspace.ActionsAsync(document);

        actions.ShouldBeEmpty();
    }

    [Fact(DisplayName = "A newly visible option class must not capture an inherited name lookup")]
    public async Task FixShouldNotRebindReferencesInDerivedClasses()
    {
        using var workspace = new OptionWorkspace();
        var document = workspace.AddDocument(SimpleOptions);
        var other = workspace.AddDocument("""
            class Settings;
            class Child : Owner { private Settings Create() => new(); }
            """, "Child.cs", document.Project);
        var compilation = await other.Project.GetCompilationAsync(OptionWorkspace.Token);
        compilation!.GetDiagnostics(OptionWorkspace.Token).ShouldNotContain(item => item.Severity == DiagnosticSeverity.Error);

        var actions = await workspace.ActionsAsync(other.Project.GetDocument(document.Id)!);

        actions.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Generated source files are not edited")]
    public async Task FixShouldSkipGeneratedFiles()
    {
        using var workspace = new OptionWorkspace();
        var document = workspace.AddDocument(SimpleOptions, "Options.g.cs");

        var actions = await workspace.ActionsAsync(document);

        actions.ShouldBeEmpty();
    }

    [Fact(DisplayName = "A document shared by several projects is not changed in just one compilation")]
    public async Task FixShouldSkipLinkedFiles()
    {
        using var workspace = new OptionWorkspace();
        var first = workspace.AddProject("First");
        var second = workspace.AddProject("Second");
        var path = Path.Combine(Path.GetTempPath(), "LinkedOptions.cs");
        var text = "using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options; " + SimpleOptions;
        var document = workspace.Current.GetProject(first.Id)!.AddDocument("Options.cs", text, filePath: path);
        var linked = document.Project.Solution.GetProject(second.Id)!.AddDocument("Options.cs", text, filePath: path);

        var actions = await workspace.ActionsAsync(linked);

        actions.ShouldBeEmpty();
    }
}
