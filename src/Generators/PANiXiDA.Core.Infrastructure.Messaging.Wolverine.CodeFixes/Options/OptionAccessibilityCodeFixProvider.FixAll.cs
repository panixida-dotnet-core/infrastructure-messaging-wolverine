using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.CodeFixes.Options;

public sealed partial class OptionAccessibilityCodeFixProvider
{
    private sealed class OptionFixAll : FixAllProvider
    {
        internal static OptionFixAll Instance { get; } = new();

        public override async Task<CodeAction?> GetFixAsync(FixAllContext fixAllContext)
        {
            if (fixAllContext.CodeActionEquivalenceKey is not (null or EquivalenceKey))
            {
                return null;
            }

            var solution = fixAllContext.Solution;
            foreach (var project in GetProjects(fixAllContext))
            {
                var diagnostics = fixAllContext.Scope == FixAllScope.Document && fixAllContext.Document is { } document
                    ? await fixAllContext.GetDocumentDiagnosticsAsync(document).ConfigureAwait(false)
                    : await fixAllContext.GetAllDiagnosticsAsync(project).ConfigureAwait(false);
                solution = await ApplyAsync(solution, project, diagnostics, fixAllContext.CancellationToken).ConfigureAwait(false);
            }

            return solution == fixAllContext.Solution ? null : CreateAction(solution);
        }

        private static async Task<Solution> ApplyAsync(Solution solution, Project project,
            IEnumerable<Diagnostic> diagnostics, CancellationToken token)
        {
            var sourceDiagnostics = diagnostics.Where(item => item.Location.IsInSource);
            foreach (var group in sourceDiagnostics.GroupBy(item => item.Location.SourceTree))
            {
                if (project.GetDocument(group.Key) is not { } original)
                {
                    continue;
                }

                foreach (var diagnostic in group.OrderByDescending(item => item.Location.SourceSpan.Start))
                {
                    token.ThrowIfCancellationRequested();
                    var current = solution.GetDocument(original.Id)!;
                    solution = await TryChangeAsync(current, diagnostic, token).ConfigureAwait(false) ?? solution;
                }
            }

            return solution;
        }

        private static IEnumerable<Project> GetProjects(FixAllContext context) => context.Scope switch
        {
            FixAllScope.Document or FixAllScope.Project => [context.Project],
            FixAllScope.Solution => context.Solution.Projects.Where(project => project.Language == LanguageNames.CSharp),
            _ => [],
        };
    }
}
