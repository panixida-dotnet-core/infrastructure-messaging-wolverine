using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Text;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.CodeFixes.Options;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.CodeFixes.UnitTests.Workspace;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.CodeFixes.UnitTests.Options;

public sealed partial class OptionAccessibilityCodeFixProviderTests
{
    private const string SecondFile = "Second.cs";
    private const string PeerProject = "Peer";

    [Theory(DisplayName = "Fix All updates every safe option class within the selected scope")]
    [InlineData(FixAllScope.Document)]
    [InlineData(FixAllScope.Project)]
    [InlineData(FixAllScope.Solution)]
    public async Task FixAllShouldRespectScopeAndSkipUnsafeEdits(FixAllScope scope)
    {
        using var workspace = new OptionWorkspace();
        var first = workspace.AddDocument("""
            class Host
            {
                private class First : KafkaConsumerOption;
                private class Invalid : KafkaBrokerOption { public object Value { get; set; } }
                private class Second : RecurringCommandOption;
            }
            """);
        var second = workspace.AddDocument(SimpleOptions, SecondFile, first.Project);
        var other = workspace.AddDocument(SimpleOptions, project: workspace.AddProject(PeerProject));
        var document = workspace.Current.GetDocument(first.Id)!;
        var context = new FixAllContext(document, workspace.Provider, scope, nameof(OptionAccessibilityCodeFixProvider),
            workspace.Provider.FixableDiagnosticIds, workspace, OptionWorkspace.Token);

        var action = await workspace.Provider.GetFixAllProvider().GetFixAsync(context);
        var solution = await OptionWorkspace.ApplyAsync(action.ShouldNotBeNull());

        var text = (await solution.GetDocument(first.Id)!.GetTextAsync(OptionWorkspace.Token)).ToString();
        text.ShouldContain("internal class First");
        text.ShouldContain("internal class Second");
        text.ShouldContain("private class Invalid");
        await AssertAccessibilityAsync(solution, second, scope != FixAllScope.Document);
        await AssertAccessibilityAsync(solution, other, scope == FixAllScope.Solution);
        var remaining = await workspace.GetDocumentDiagnosticsAsync(solution.GetDocument(first.Id)!, OptionWorkspace.Token);
        remaining.ShouldHaveSingleItem().GetMessage().ShouldContain("'Invalid'");
    }

    [Theory(DisplayName = "Fix All offers no action for unsupported options or an unrelated equivalence key")]
    [InlineData("file class Settings : KafkaBrokerOption;", null)]
    [InlineData(SimpleOptions, "OtherFix")]
    public async Task FixAllShouldSkipInapplicableChanges(string code, string? key)
    {
        using var workspace = new OptionWorkspace();
        var document = workspace.AddDocument(code);
        var context = new FixAllContext(document, workspace.Provider, FixAllScope.Document, key,
            workspace.Provider.FixableDiagnosticIds, workspace, OptionWorkspace.Token);

        var action = await workspace.Provider.GetFixAllProvider().GetFixAsync(context);

        action.ShouldBeNull();
    }

    [Fact(DisplayName = "Fix All ignores diagnostics from an earlier document snapshot")]
    public async Task FixAllShouldIgnoreStaleTrees()
    {
        using var workspace = new OptionWorkspace();
        var original = workspace.AddDocument(SimpleOptions);
        var current = original.WithText(SourceText.From("class Unrelated;"));
        using var previous = new OptionWorkspace(original.Project);
        var context = new FixAllContext(current, workspace.Provider, FixAllScope.Project, null,
            workspace.Provider.FixableDiagnosticIds, previous, OptionWorkspace.Token);

        var action = await workspace.Provider.GetFixAllProvider().GetFixAsync(context);

        action.ShouldBeNull();
    }

    [Fact(DisplayName = "Unsupported Fix All scopes cannot widen a project by accident")]
    public async Task FixAllShouldIgnoreCustomScope()
    {
        using var workspace = new OptionWorkspace();
        var document = workspace.AddDocument(SimpleOptions);
        var context = new FixAllContext(document, workspace.Provider, FixAllScope.Custom, null,
            workspace.Provider.FixableDiagnosticIds, workspace, OptionWorkspace.Token);

        var action = await workspace.Provider.GetFixAllProvider().GetFixAsync(context);

        action.ShouldBeNull();
    }

    private static async Task AssertAccessibilityAsync(Solution solution, Document document, bool expectedChange)
    {
        var original = (await document.GetTextAsync(OptionWorkspace.Token)).ToString();
        var updated = await solution.GetDocument(document.Id)!.GetTextAsync(OptionWorkspace.Token);
        updated.ToString().ShouldBe(expectedChange ? original.Replace("private", "internal") : original);
    }
}
