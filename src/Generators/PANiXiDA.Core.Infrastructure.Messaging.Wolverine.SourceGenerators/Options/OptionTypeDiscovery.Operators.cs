using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

using TypeSubstitutions = System.Collections.Generic.Dictionary<Microsoft.CodeAnalysis.ITypeParameterSymbol, Microsoft.CodeAnalysis.ITypeSymbol>;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionTypeDiscovery
{
    private const string FalseOperator = "op_False";
    private const string TrueOperator = "op_True";
    private const string NullableValueProperty = "Value";
    private const string TupleItemPrefix = "Item";

    private void VisitOperators(SemanticModel model, ExpressionSyntax expression, TypeSubstitutions substitutions)
    {
        if (model.GetConversion(expression, token).MethodSymbol is { } conversion)
        {
            VisitMethod(conversion, substitutions);
        }
        if (expression is CastExpressionSyntax or BinaryExpressionSyntax or PrefixUnaryExpressionSyntax or PostfixUnaryExpressionSyntax or AssignmentExpressionSyntax)
        {
            var operation = model.GetOperation(expression, token);
            VisitMethods(substitutions, FindOperator(operation));
            if (operation is ITupleBinaryOperation)
            {
                var comparison = (BinaryExpressionSyntax)expression;
                VisitTupleComparison(model, comparison.Kind(), comparison.SpanStart,
                    (comparison.Left, model.GetTypeInfo(comparison.Left, token).Type),
                    (comparison.Right, model.GetTypeInfo(comparison.Right, token).Type), substitutions);
            }
            if (operation is IBinaryOperation { OperatorMethod: not null, OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr })
            {
                VisitImplicitFlowCalls(model, expression, substitutions, disposal: false);
            }
        }
    }

    private void VisitTupleComparison(SemanticModel model, SyntaxKind kind, int position,
        (ExpressionSyntax Syntax, ITypeSymbol? Type) left, (ExpressionSyntax Syntax, ITypeSymbol? Type) right, TypeSubstitutions substitutions)
    {
        var leftParts = TupleParts(model, left.Syntax, left.Type);
        var rightParts = TupleParts(model, right.Syntax, right.Type);
        if (leftParts.Length != 0 && leftParts.Length == rightParts.Length)
        {
            for (var index = 0; index < leftParts.Length; index++)
            {
                VisitTupleComparison(model, kind, position, leftParts[index], rightParts[index], substitutions);
            }
            return;
        }
        var comparison = SyntaxFactory.BinaryExpression(kind, SyntaxFactory.ParenthesizedExpression(left.Syntax.WithoutTrivia()),
            SyntaxFactory.ParenthesizedExpression(right.Syntax.WithoutTrivia()));
        IMethodSymbol?[] methods = [model.GetSpeculativeSymbolInfo(position, comparison, SpeculativeBindingOption.BindAsExpression).Symbol as IMethodSymbol];
        foreach (var method in methods.OfType<IMethodSymbol>())
        {
            VisitMethod(method, substitutions);
            VisitTupleTruth(method, kind, substitutions);
        }
    }

    private void VisitTupleTruth(IMethodSymbol method, SyntaxKind kind, TypeSubstitutions substitutions)
    {
        var result = Substitute(method.ReturnType, ContainingArguments(method.ContainingType!, substitutions));
        var conversion = compilation.ClassifyConversion(result, compilation.GetSpecialType(SpecialType.System_Boolean));
        if (conversion.IsImplicit)
        {
            VisitMethods(substitutions, conversion.MethodSymbol);
            return;
        }
        var truth = kind == SyntaxKind.EqualsExpression ? FalseOperator : TrueOperator;
        INamedTypeSymbol?[] resultTypes = [result as INamedTypeSymbol];
        var hierarchy = resultTypes.OfType<INamedTypeSymbol>().SelectMany(type => DispatchContracts(type)
            .Where(contract => contract.TypeKind != TypeKind.Interface).Prepend(type));
        VisitMethods(substitutions, hierarchy.SelectMany(type => type.GetMembers(truth)).OfType<IMethodSymbol>().FirstOrDefault());
    }

    private (ExpressionSyntax Syntax, ITypeSymbol? Type)[] TupleParts(SemanticModel model, ExpressionSyntax expression, ITypeSymbol? type)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }
        if (expression is TupleExpressionSyntax literal)
        {
            return [.. literal.Arguments.Select(argument => (argument.Expression, model.GetTypeInfo(argument.Expression, token).Type))];
        }
        if (type is INamedTypeSymbol nullable && nullable.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            type = nullable.TypeArguments[0];
            expression = TupleMember(expression, NullableValueProperty);
        }
        return type is INamedTypeSymbol { IsTupleType: true } tuple
            ? [.. tuple.TupleElements.Select((field, index) => ((ExpressionSyntax)TupleMember(expression,
                TupleItemPrefix + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)), (ITypeSymbol?)field.Type))]
            : [];
    }

    private static MemberAccessExpressionSyntax TupleMember(ExpressionSyntax expression, string member)
        => SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
            SyntaxFactory.ParenthesizedExpression(expression.WithoutTrivia()), SyntaxFactory.IdentifierName(member));

    private void VisitTruthCondition(SemanticModel model, SyntaxNode node, TypeSubstitutions substitutions)
    {
        IOperation?[] operations = [model.GetOperation(node, token)];
        var children = operations.OfType<IOperation>().SelectMany(operation => operation.ChildOperations);
        foreach (var condition in FindTruthTests(children))
        {
            VisitMethods(substitutions, condition.OperatorMethod);
        }
    }

    private static IEnumerable<IUnaryOperation> FindTruthTests(IEnumerable<IOperation> operations)
        => operations.OfType<IUnaryOperation>().Where(unary => unary.OperatorKind is UnaryOperatorKind.True or UnaryOperatorKind.False);

    private static IMethodSymbol? FindOperator(IOperation? operation)
        => operation switch
        {
            IConversionOperation conversion => conversion.OperatorMethod,
            IUnaryOperation unary => unary.OperatorMethod,
            IBinaryOperation binary => binary.OperatorMethod,
            IIncrementOrDecrementOperation increment => increment.OperatorMethod,
            ICompoundAssignmentOperation assignment => assignment.OperatorMethod,
            _ => null,
        };
}
