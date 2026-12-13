using System.Collections.Immutable;
using System.Composition;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared.Symbols;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.CodeFixes.Options;

/// <summary>
/// Makes a private nested option class accessible to its generated binder.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(OptionAccessibilityCodeFixProvider)), Shared]
public sealed partial class OptionAccessibilityCodeFixProvider : CodeFixProvider
{
    private const string Title = "Make nested options class internal";
    private const string EquivalenceKey = nameof(OptionAccessibilityCodeFixProvider);

    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds => [WolverineConventions.UnsupportedOptionId];

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider() => OptionFixAll.Instance;

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var tree = await context.Document.GetSyntaxTreeAsync(context.CancellationToken).ConfigureAwait(false);
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Location.SourceTree == tree &&
                await TryChangeAsync(context.Document, diagnostic, context.CancellationToken).ConfigureAwait(false) is { } changed)
            {
                context.RegisterCodeFix(CreateAction(changed), diagnostic);
            }
        }
    }

    private static CodeAction CreateAction(Solution solution) =>
        CodeAction.Create(Title, _ => Task.FromResult(solution), EquivalenceKey);

    private static async Task<Solution?> TryChangeAsync(Document document, Diagnostic diagnostic, CancellationToken token)
    {
        if (diagnostic.Id != WolverineConventions.UnsupportedOptionId ||
            !diagnostic.Properties.TryGetValue(WolverineConventions.InaccessibleOptionProperty, out var name) ||
            document is SourceGeneratedDocument || !document.GetLinkedDocumentIds().IsEmpty)
        {
            return null;
        }

        var span = diagnostic.Location.SourceSpan;
        var root = await document.GetSyntaxRootAsync(token).ConfigureAwait(false);
        if (root is null || !root.FullSpan.Contains(span) ||
            root.FindToken(span.Start).Parent is not ClassDeclarationSyntax declaration ||
            declaration.Identifier.Span != span || !declaration.Modifiers.Any(SyntaxKind.PrivateKeyword) ||
            declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            return null;
        }

        var model = await document.GetSemanticModelAsync(token).ConfigureAwait(false);
        if (model is null || IsGenerated(document, root, model.Compilation, token) ||
            model.GetDeclaredSymbol(declaration, token) is not { } type ||
            !IsEligible(type, name, model.Compilation))
        {
            return null;
        }

        var modifier = declaration.Modifiers.First(item => item.IsKind(SyntaxKind.PrivateKeyword));
        var replacement = SyntaxFactory.Token(SyntaxKind.InternalKeyword).WithTriviaFrom(modifier);
        var changed = document.WithSyntaxRoot(root.ReplaceToken(modifier, replacement));
        return await IsValidAsync(changed, modifier.SpanStart, token).ConfigureAwait(false) ? changed.Project.Solution : null;
    }

    private static bool IsEligible(INamedTypeSymbol type, string? name, Compilation compilation)
    {
        return type.DeclaredAccessibility == Accessibility.Private && !type.IsAbstract &&
            type.ContainingType is { } container && !TypeDiscovery.HasTypeParameters(type) &&
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == name &&
            compilation.IsSymbolAccessibleWithin(container, compilation.Assembly);
    }
}
