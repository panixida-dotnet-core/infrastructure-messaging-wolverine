using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

using TypeSubstitutions = System.Collections.Generic.Dictionary<Microsoft.CodeAnalysis.ITypeParameterSymbol, Microsoft.CodeAnalysis.ITypeSymbol>;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionTypeDiscovery
{
    private void VisitImplicitAwaits(SemanticModel model, int position, TypeSubstitutions substitutions, params IMethodSymbol?[] methods)
    {
        foreach (var method in methods.OfType<IMethodSymbol>())
        {
            var statement = SyntaxFactory.ExpressionStatement(SyntaxFactory.AwaitExpression(DefaultExpression(method.ReturnType)));
            model.TryGetSpeculativeSemanticModel(position, statement, out var speculative);
            SemanticModel?[] bindings = [speculative];
            foreach (var binding in bindings.OfType<SemanticModel>())
            {
                VisitAwait(binding.GetAwaitExpressionInfo((AwaitExpressionSyntax)statement.Expression), substitutions);
            }
        }
    }

    private void VisitAwait(AwaitExpressionInfo awaiter, TypeSubstitutions substitutions)
    {
        VisitMethods(substitutions, awaiter.GetAwaiterMethod, awaiter.IsCompletedProperty?.GetMethod, awaiter.GetResultMethod);
        ITypeSymbol?[] returnTypes = [awaiter.GetAwaiterMethod?.ReturnType];
        foreach (var declaredType in returnTypes.OfType<ITypeSymbol>())
        {
            if (Substitute(declaredType, substitutions) is INamedTypeSymbol closedType)
            {
                VisitAwaitContinuation(declaredType, closedType, substitutions);
            }
        }
    }

    private void VisitAwaitContinuation(ITypeSymbol declaredType, INamedTypeSymbol awaiter, TypeSubstitutions substitutions)
    {
        INamedTypeSymbol?[] contracts =
        [
            declaredType.AllInterfaces.Any(type => SymbolEqualityComparer.Default.Equals(type, criticalNotifyCompletion))
                ? criticalNotifyCompletion : notifyCompletion,
        ];
        var methods = contracts.OfType<INamedTypeSymbol>().SelectMany(type => type.GetMembers()).OfType<IMethodSymbol>();
        foreach (var method in methods)
        {
            if (awaiter.TypeKind == TypeKind.Interface)
            {
                TrackDispatch(awaiter.OriginalDefinition, method);
            }
            VisitMethods(substitutions, awaiter.FindImplementationForInterfaceMember(method) as IMethodSymbol);
        }
    }

    private void VisitImplicitFlowCalls(SemanticModel model, SyntaxNode node, TypeSubstitutions substitutions, bool disposal)
    {
        foreach (var operation in new[] { model.GetOperation(node, token) }.OfType<IOperation>())
        {
            var root = operation;
            while (root.Parent is { } parent)
            {
                root = parent;
            }
            var syntax = root.Syntax;
            var key = (syntax.SyntaxTree, syntax.SpanStart, syntax.Span.Length);
            if (!implicitFlowCalls.TryGetValue(key, out var calls))
            {
                ControlFlowGraph?[] graphs = [ControlFlowGraph.Create(syntax, model, token)];
                calls = [.. graphs.OfType<ControlFlowGraph>().SelectMany(GetImplicitFlowCalls)];
                implicitFlowCalls.Add(key, calls);
            }
            var methods = calls.Where(call => call.Disposal == disposal && node.Span.Contains(call.Syntax.Span)).Select(call => call.Method);
            foreach (var method in methods)
            {
                VisitMethod(method, substitutions);
                if (method.Name == DisposeAsyncMethod)
                {
                    VisitImplicitAwaits(model, node.SpanStart, substitutions, method);
                }
            }
        }
    }

    private IEnumerable<(SyntaxNode Syntax, IMethodSymbol Method, bool Disposal)> GetImplicitFlowCalls(ControlFlowGraph graph)
    {
        var operations = graph.Blocks.SelectMany(block => block.Operations.Concat(new[] { block.BranchValue }.OfType<IOperation>()))
            .SelectMany(operation => operation.DescendantsAndSelf()).ToArray();
        foreach (var call in operations.OfType<IInvocationOperation>()
            .Where(call => call.IsImplicit && call.TargetMethod.Name is DisposeMethod or DisposeAsyncMethod))
        {
            yield return (call.Syntax, call.TargetMethod, true);
        }
        var truthCalls = FindTruthTests(operations)
            .SelectMany(unary => new[] { unary.OperatorMethod }.OfType<IMethodSymbol>().Select(method => (unary.Syntax, method, false)));
        foreach (var call in truthCalls)
        {
            yield return call;
        }
        var nested = graph.LocalFunctions.Select(method => graph.GetLocalFunctionControlFlowGraph(method, token))
            .Concat(operations.OfType<IFlowAnonymousFunctionOperation>()
                .Select(function => graph.GetAnonymousFunctionControlFlowGraph(function, token)));
        foreach (var inner in nested.SelectMany(GetImplicitFlowCalls))
        {
            yield return inner;
        }
    }

    private void VisitDeclaredAsyncBuilder(SemanticModel model, SyntaxNode node, TypeSubstitutions substitutions)
    {
        if (node is AnonymousFunctionExpressionSyntax)
        {
            IOperation?[] operations = [model.GetOperation(node, token)];
            foreach (var operation in operations.OfType<IAnonymousFunctionOperation>())
            {
                VisitAsyncBuilder(operation.Symbol, substitutions);
            }
            return;
        }
        IMethodSymbol?[] methods = [model.GetDeclaredSymbol(node, token) as IMethodSymbol];
        foreach (var method in methods.OfType<IMethodSymbol>())
        {
            VisitAsyncBuilder(method, substitutions);
        }
    }

    private void VisitAsyncBuilder(IMethodSymbol method, TypeSubstitutions substitutions)
    {
        if (!method.IsAsync)
        {
            return;
        }
        var attributes = method.GetAttributes().Concat(method.ReturnType.GetAttributes());
        if (attributes.FirstOrDefault(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, asyncBuilderAttribute))?
            .ConstructorArguments.FirstOrDefault().Value is not INamedTypeSymbol builder)
        {
            return;
        }
        if (builder.IsUnboundGenericType)
        {
            if (Substitute(method.ReturnType, substitutions) is not INamedTypeSymbol result || result.TypeArguments.Length != builder.Arity)
            {
                return;
            }
            builder = builder.OriginalDefinition.Construct([.. result.TypeArguments]);
        }
        if (!HasSource(builder) && !templates.HasExports(builder.ContainingAssembly!))
        {
            return;
        }
        if (!asyncBuilders.Add(builder))
        {
            return;
        }
        var bases = DispatchContracts(builder).Where(type => type.TypeKind != TypeKind.Interface).Concat([builder]);
        var members = bases.SelectMany(type => type.GetMembers()).Where(member => AsyncBuilderMemberNames.Contains(member.Name, StringComparer.Ordinal));
        foreach (var member in members)
        {
            VisitAsyncBuilderMember(member, substitutions);
        }
    }

    private void VisitAsyncBuilderMember(ISymbol member, TypeSubstitutions substitutions)
    {
        VisitPatternMember(member, substitutions);
        if (collectTemplates || member is not IMethodSymbol { IsGenericMethod: true } method || !HasSource(method))
        {
            return;
        }
        var arguments = ContainingArguments(method.ContainingType!, substitutions);
        var discovery = new OptionTypeDiscovery(compilation, templates, collectTemplates: true, token);
        foreach (var template in discovery.DiscoverTemplates(method.OriginalDefinition))
        {
            AddType(Substitute(template, arguments));
        }
    }
}
