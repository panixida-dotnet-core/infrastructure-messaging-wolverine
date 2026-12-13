using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

using TypeSubstitutions = System.Collections.Generic.Dictionary<Microsoft.CodeAnalysis.ITypeParameterSymbol, Microsoft.CodeAnalysis.ITypeSymbol>;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionTypeDiscovery
{
    private const string AddMethod = "Add";
    private const string SpreadItemName = "__wolverineSpreadItem";
    private const string ImplicitType = "var";
    private const string ActionType = "global::System.Action";

    private void VisitCollectionExpression(SemanticModel model, CollectionExpressionSyntax collection, TypeSubstitutions substitutions)
    {
        IOperation?[] operations = [model.GetOperation(collection, token)];
        foreach (var operation in operations.OfType<ICollectionExpressionOperation>())
        {
            VisitMethods(substitutions, operation.ConstructMethod);
            VisitCollectionAdds(model, collection, operation, substitutions);
            foreach (var spread in operation.Elements.OfType<ISpreadOperation>())
            {
                VisitMethods(substitutions, spread.ElementConversion.MethodSymbol);
                VisitIteration(BindSpreadIteration(model, (SpreadElementSyntax)spread.Syntax), substitutions);
            }
        }
    }

    private void VisitCollectionAdds(SemanticModel model, CollectionExpressionSyntax collection, ICollectionExpressionOperation operation,
        TypeSubstitutions substitutions)
    {
        if (operation.ConstructMethod is not { MethodKind: MethodKind.Constructor } constructor)
        {
            return;
        }

        var receiver = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
            DefaultExpression(constructor.ContainingType), SyntaxFactory.IdentifierName(AddMethod));
        var elements = collection.Elements.OfType<ExpressionElementSyntax>()
            .Select(element => (element.Expression.WithoutTrivia(), element.Expression.SpanStart));
        var spreads = operation.Elements.OfType<ISpreadOperation>().Where(spread => spread.ElementType is not null)
            .Select(spread => ((ExpressionSyntax)DefaultExpression(spread.ElementType!), spread.Syntax.SpanStart));
        foreach (var (element, position) in elements.Concat(spreads))
        {
            var call = SyntaxFactory.InvocationExpression(receiver,
                SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Argument(element))));
            var symbol = model.GetSpeculativeSymbolInfo(position, call, SpeculativeBindingOption.BindAsExpression).Symbol;
            VisitMethods(substitutions, symbol as IMethodSymbol);
        }
    }

    private static DefaultExpressionSyntax DefaultExpression(ITypeSymbol type)
        => SyntaxFactory.DefaultExpression(SyntaxFactory.ParseTypeName(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));

    private static ForEachStatementInfo BindSpreadIteration(SemanticModel model, SpreadElementSyntax spread)
    {
        var loop = SyntaxFactory.ForEachStatement(SyntaxFactory.IdentifierName(ImplicitType),
            SyntaxFactory.Identifier(SpreadItemName), spread.Expression.WithoutTrivia(), SyntaxFactory.Block());
        if (model.TryGetSpeculativeSemanticModel(spread.SpanStart, loop, out var body))
        {
            return body.GetForEachStatementInfo(loop);
        }

        var lambda = SyntaxFactory.ParenthesizedLambdaExpression(SyntaxFactory.Block(loop));
        var cast = SyntaxFactory.CastExpression(SyntaxFactory.ParseTypeName(ActionType),
            SyntaxFactory.ParenthesizedExpression(lambda));
        var initializer = SyntaxFactory.EqualsValueClause(cast);
        return model.TryGetSpeculativeSemanticModel(spread.SpanStart, initializer, out var field)
            ? field.GetForEachStatementInfo(initializer.DescendantNodes().OfType<ForEachStatementSyntax>().First())
            : default;
    }

    private void VisitIteration(ForEachStatementInfo iteration, TypeSubstitutions substitutions)
        => VisitMethods(substitutions, iteration.GetEnumeratorMethod, iteration.MoveNextMethod, iteration.CurrentProperty?.GetMethod,
            iteration.DisposeMethod, iteration.CurrentConversion.MethodSymbol, iteration.ElementConversion.MethodSymbol);

    private void VisitCollectionInitializer(SemanticModel model, InitializerExpressionSyntax initializer, TypeSubstitutions substitutions)
    {
        var additions = initializer.Expressions.Select(expression => model.GetCollectionInitializerSymbolInfo(expression, token).Symbol);
        foreach (var method in additions.OfType<IMethodSymbol>())
        {
            VisitMethod(method, substitutions);
        }
    }
}
