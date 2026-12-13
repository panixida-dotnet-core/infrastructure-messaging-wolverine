using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

using TypeSubstitutions = System.Collections.Generic.Dictionary<Microsoft.CodeAnalysis.ITypeParameterSymbol, Microsoft.CodeAnalysis.ITypeSymbol>;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionTypeDiscovery
{
    private const string PinnableReferenceMethod = "GetPinnableReference";

    private void VisitImplicitCalls(SemanticModel model, SyntaxNode node, TypeSubstitutions substitutions)
    {
        if (node is ExpressionSyntax expression)
        {
            VisitOperators(model, expression, substitutions);
        }

        switch (node)
        {
            case MethodDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax:
                VisitDeclaredAsyncBuilder(model, node, substitutions);
                break;
            case InvocationExpressionSyntax or ConstructorInitializerSyntax:
                VisitExternalArguments(model.GetOperation(node, token), substitutions);
                break;
            case BaseObjectCreationExpressionSyntax:
                var creation = model.GetOperation(node, token);
                if (creation is ITypeParameterObjectCreationOperation parameterCreation)
                {
                    VisitTypeParameterCreation(parameterCreation, substitutions);
                }
                else
                {
                    VisitExternalArguments(creation, substitutions);
                }
                break;
            case FixedStatementSyntax fixedStatement:
                VisitFixed(model, fixedStatement, substitutions);
                break;
            case WithExpressionSyntax:
                if (model.GetOperation(node, token) is IWithOperation operation)
                {
                    VisitMethods(substitutions, operation.CloneMethod);
                }
                break;
            case ElementAccessExpressionSyntax or ElementBindingExpressionSyntax:
                if (model.GetOperation(node, token) is IImplicitIndexerReferenceOperation indexer)
                {
                    VisitPatternMember(indexer.LengthSymbol, substitutions);
                    VisitPatternMember(indexer.IndexerSymbol, substitutions);
                }
                break;
            case InitializerExpressionSyntax initializer when initializer.IsKind(SyntaxKind.CollectionInitializerExpression):
                VisitCollectionInitializer(model, initializer, substitutions);
                break;
            case CommonForEachStatementSyntax enumeration:
                VisitEnumeration(model, enumeration, substitutions);
                break;
            case CollectionExpressionSyntax collection:
                VisitCollectionExpression(model, collection, substitutions);
                break;
            case QueryExpressionSyntax query:
                VisitQuery(model, query, substitutions);
                break;
            case InterpolatedStringExpressionSyntax interpolation:
                VisitInterpolation(model, interpolation, substitutions);
                break;
            case AssignmentExpressionSyntax { Left: DeclarationExpressionSyntax or TupleExpressionSyntax } assignment:
                VisitDeconstruction(model.GetDeconstructionInfo(assignment), substitutions);
                break;
            case PatternSyntax pattern when pattern.Parent is not (PatternSyntax or SubpatternSyntax):
                VisitPattern(model, pattern, substitutions);
                break;
            case AwaitExpressionSyntax awaitExpression:
                VisitAwait(model.GetAwaitExpressionInfo(awaitExpression), substitutions);
                break;
            case IfStatementSyntax or ConditionalExpressionSyntax or ForStatementSyntax or WhileStatementSyntax or DoStatementSyntax or
                CatchClauseSyntax or CasePatternSwitchLabelSyntax or SwitchExpressionArmSyntax:
                VisitTruthCondition(model, node, substitutions);
                break;
            case UsingStatementSyntax:
            case LocalDeclarationStatementSyntax declaration when declaration.UsingKeyword.RawKind != 0:
                VisitImplicitFlowCalls(model, node, substitutions, disposal: true);
                break;
        }
    }

    private void VisitFixed(SemanticModel model, FixedStatementSyntax statement, TypeSubstitutions substitutions)
    {
        var expressions = statement.Declaration.Variables.Select(variable => variable.Initializer).OfType<EqualsValueClauseSyntax>()
            .Select(initializer => initializer.Value);
        foreach (var expression in expressions)
        {
            var type = model.GetTypeInfo(expression, token).Type;
            if (type is IArrayTypeSymbol || SymbolEqualityComparer.Default.Equals(type, compilation.GetSpecialType(SpecialType.System_String)))
            {
                continue;
            }
            var call = SyntaxFactory.InvocationExpression(SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                SyntaxFactory.ParenthesizedExpression(expression.WithoutTrivia()), SyntaxFactory.IdentifierName(PinnableReferenceMethod)));
            VisitMethods(substitutions, model.GetSpeculativeSymbolInfo(expression.SpanStart, call, SpeculativeBindingOption.BindAsExpression).Symbol as IMethodSymbol);
        }
    }

    private void VisitTypeParameterCreation(ITypeParameterObjectCreationOperation creation, TypeSubstitutions substitutions)
    {
        if (Substitute(creation.Type!, substitutions) is INamedTypeSymbol type)
        {
            VisitMethods(substitutions, type.InstanceConstructors.FirstOrDefault(constructor => constructor.Parameters.IsEmpty));
        }
    }

    private void VisitEnumeration(SemanticModel model, CommonForEachStatementSyntax enumeration, TypeSubstitutions substitutions)
    {
        var iteration = model.GetForEachStatementInfo(enumeration);
        VisitIteration(iteration, substitutions);
        if (enumeration.AwaitKeyword.RawKind != 0)
        {
            VisitImplicitAwaits(model, enumeration.SpanStart, substitutions, iteration.MoveNextMethod, iteration.DisposeMethod);
        }
        if (enumeration is ForEachVariableStatementSyntax deconstruction)
        {
            VisitDeconstruction(model.GetDeconstructionInfo(deconstruction), substitutions);
        }
    }

    private void VisitQuery(SemanticModel model, QueryExpressionSyntax query, TypeSubstitutions substitutions)
    {
        IOperation?[] operations = [model.GetOperation(query, token)];
        var calls = operations.OfType<ITranslatedQueryOperation>()
            .SelectMany(operation => operation.Operation.DescendantsAndSelf()).OfType<IInvocationOperation>();
        foreach (var call in calls)
        {
            VisitMethod(call.TargetMethod, substitutions);
            VisitExternalArguments(call, substitutions);
        }
    }

    private void VisitInterpolation(SemanticModel model, InterpolatedStringExpressionSyntax interpolation, TypeSubstitutions substitutions)
    {
        IOperation?[] operations = [model.GetOperation(interpolation, token)];
        foreach (var content in operations.OfType<IInterpolatedStringOperation>())
        {
            var parent = content.Parent;
            while (parent is IInterpolatedStringAdditionOperation)
            {
                parent = parent.Parent;
            }
            if (parent is not IInterpolatedStringHandlerCreationOperation handler)
            {
                continue;
            }

            foreach (var creation in handler.ChildOperations.OfType<IObjectCreationOperation>())
            {
                VisitMethods(substitutions, creation.Constructor);
            }
            var appends = content.Parts.OfType<IInterpolatedStringAppendOperation>().Select(append => append.AppendCall).OfType<IInvocationOperation>();
            foreach (var append in appends)
            {
                VisitMethod(append.TargetMethod, substitutions);
            }
        }
    }

    private void VisitDeconstruction(DeconstructionInfo deconstruction, TypeSubstitutions substitutions)
    {
        VisitMethods(substitutions, deconstruction.Method, deconstruction.Conversion?.MethodSymbol);
        foreach (var nested in deconstruction.Nested.AsSpan())
        {
            VisitDeconstruction(nested, substitutions);
        }
    }

    private void VisitPattern(SemanticModel model, PatternSyntax pattern, TypeSubstitutions substitutions)
    {
        while (pattern is ParenthesizedPatternSyntax parenthesized)
        {
            pattern = parenthesized.Pattern;
        }
        IOperation?[] roots = [model.GetOperation(pattern, token)];
        var operations = roots.OfType<IOperation>().SelectMany(operation => operation.DescendantsAndSelf());
        foreach (var operation in operations)
        {
            switch (operation)
            {
                case IRecursivePatternOperation recursive:
                    VisitPatternMember(recursive.DeconstructSymbol, substitutions);
                    break;
                case IPropertySubpatternOperation subpattern:
                    foreach (var member in subpattern.Member.DescendantsAndSelf().OfType<IMemberReferenceOperation>())
                    {
                        VisitPatternMember(member.Member, substitutions);
                    }
                    break;
                case IListPatternOperation list:
                    VisitPatternMember(list.LengthSymbol, substitutions);
                    VisitPatternMember(list.IndexerSymbol, substitutions);
                    break;
                case ISlicePatternOperation slice:
                    VisitPatternMember(slice.SliceSymbol, substitutions);
                    break;
            }
        }
    }

    private void VisitPatternMember(ISymbol? symbol, TypeSubstitutions substitutions)
    {
        switch (symbol)
        {
            case IMethodSymbol method:
                VisitMethod(method, substitutions);
                break;
            case IPropertySymbol property:
                VisitMethods(substitutions, property.GetMethod);
                break;
            case IFieldSymbol { ContainingType.IsGenericType: true } field:
                VisitGenericField(field, substitutions);
                break;
        }
    }
}
