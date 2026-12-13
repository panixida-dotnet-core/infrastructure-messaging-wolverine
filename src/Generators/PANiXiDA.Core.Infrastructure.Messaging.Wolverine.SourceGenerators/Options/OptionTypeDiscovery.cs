using System.Runtime.CompilerServices;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using TypeSubstitutions = System.Collections.Generic.Dictionary<Microsoft.CodeAnalysis.ITypeParameterSymbol, Microsoft.CodeAnalysis.ITypeSymbol>;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionTypeDiscovery(Compilation compilation, GenericOptionTemplates templates, bool collectTemplates, CancellationToken token)
{
    private const string KeyValuePairName = "System.Collections.Generic.KeyValuePair`2";
    private const string CollectionName = "System.Collections.ICollection";
    private const string ListName = "System.Collections.IList";
    private const string DictionaryName = "System.Collections.IDictionary";
    private const string GenericCollectionName = "System.Collections.Generic.ICollection`1";
    private const string GenericListName = "System.Collections.Generic.IList`1";
    private const string GenericReadOnlyCollectionName = "System.Collections.Generic.IReadOnlyCollection`1";
    private const string GenericReadOnlyListName = "System.Collections.Generic.IReadOnlyList`1";
    private const string GenericDictionaryName = "System.Collections.Generic.IDictionary`2";
    private const string GenericReadOnlyDictionaryName = "System.Collections.Generic.IReadOnlyDictionary`2";
    private const string EnumerableName = "System.Collections.IEnumerable";
    private const string GenericEnumerableName = "System.Collections.Generic.IEnumerable`1";
    private const string AsyncEnumerableName = "System.Collections.Generic.IAsyncEnumerable`1";
    private const string AsyncBuilderAttributeName = "System.Runtime.CompilerServices.AsyncMethodBuilderAttribute";
    private const string NotifyCompletionName = "System.Runtime.CompilerServices.INotifyCompletion";
    private const string CriticalNotifyCompletionName = "System.Runtime.CompilerServices.ICriticalNotifyCompletion";

    private const string DisposeMethod = "Dispose";
    private const string DisposeAsyncMethod = "DisposeAsync";

    private static readonly string[] AsyncBuilderMemberNames =
    [
        nameof(AsyncTaskMethodBuilder.Create),
        nameof(AsyncTaskMethodBuilder.Task),
        nameof(AsyncTaskMethodBuilder.Start),
        nameof(AsyncTaskMethodBuilder.SetStateMachine),
        nameof(AsyncTaskMethodBuilder.SetException),
        nameof(AsyncTaskMethodBuilder.SetResult),
        nameof(AsyncTaskMethodBuilder.AwaitOnCompleted),
        nameof(AsyncTaskMethodBuilder.AwaitUnsafeOnCompleted),
    ];
    private static readonly string[] CollectionContractNames =
    [
        CollectionName, ListName, DictionaryName,
        GenericCollectionName, GenericListName,
        GenericReadOnlyCollectionName, GenericReadOnlyListName,
        GenericDictionaryName, GenericReadOnlyDictionaryName,
    ];

    private static readonly Func<ITypeSymbol, bool> IsOpenArgument = new(ContainsTypeParameter);
    private readonly HashSet<INamedTypeSymbol> types = new(SymbolEqualityComparer.Default);
    private readonly HashSet<INamedTypeSymbol> asyncBuilders = new(SymbolEqualityComparer.Default);
    private readonly HashSet<INamedTypeSymbol> optionTemplates = new(SymbolEqualityComparer.Default);
    private readonly HashSet<string> visited = new(StringComparer.Ordinal);
    private readonly RecursionGuard active = new();
    private readonly RecursionGuard activeMethods = new();
    private readonly RecursionGuard activeInstanceInitializers = new();
    private readonly Dictionary<INamedTypeSymbol, MethodDispatch> methodDispatches = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<(SyntaxTree Tree, int Start, int Length), (SyntaxNode Syntax, IMethodSymbol Method, bool Disposal)[]> implicitFlowCalls = [];
    private readonly INamedTypeSymbol[] collectionDefinitions =
        [.. CollectionContractNames.Select(compilation.GetTypeByMetadataName).OfType<INamedTypeSymbol>()];
    private readonly INamedTypeSymbol? keyValuePair = compilation.GetTypeByMetadataName(KeyValuePairName);
    private readonly INamedTypeSymbol? enumerable = compilation.GetTypeByMetadataName(EnumerableName);
    private readonly INamedTypeSymbol? genericEnumerable = compilation.GetTypeByMetadataName(GenericEnumerableName);
    private readonly INamedTypeSymbol? asyncEnumerable = compilation.GetTypeByMetadataName(AsyncEnumerableName);
    private readonly INamedTypeSymbol? asyncBuilderAttribute = compilation.GetTypeByMetadataName(AsyncBuilderAttributeName);
    private readonly INamedTypeSymbol? notifyCompletion = compilation.GetTypeByMetadataName(NotifyCompletionName);
    private readonly INamedTypeSymbol? criticalNotifyCompletion = compilation.GetTypeByMetadataName(CriticalNotifyCompletionName);

    internal bool HasOptionTemplates => optionTemplates.Count != 0;

    internal IEnumerable<INamedTypeSymbol> Discover()
    {
        foreach (var tree in compilation.SyntaxTrees)
        {
            Visit(tree.GetRoot(token), new TypeSubstitutions(SymbolEqualityComparer.Default));
        }
        return types;
    }

    internal IEnumerable<INamedTypeSymbol> DiscoverTemplates(ISymbol member)
    {
        var substitutions = new TypeSubstitutions(SymbolEqualityComparer.Default);
        if (member is IMethodSymbol method)
        {
            VisitMethod(method, substitutions);
        }
        else
        {
            VisitGenericField((IFieldSymbol)member, substitutions);
        }
        return optionTemplates;
    }

    private void Visit(SyntaxNode root, TypeSubstitutions substitutions)
    {
        var model = templates.GetModel(root.SyntaxTree);
        foreach (var node in root.DescendantNodes())
        {
            token.ThrowIfCancellationRequested();
            VisitImplicitCalls(model, node, substitutions);
            if (!IsSymbolReference(node))
            {
                continue;
            }
            var symbol = model.GetSymbolInfo(node, token).Symbol;
            if (symbol is INamedTypeSymbol type)
            {
                AddType(Substitute(type, substitutions));
            }
            else if (symbol is IMethodSymbol method)
            {
                VisitMethod(method, substitutions);
            }
            else if (symbol is IPropertySymbol property)
            {
                VisitMethods(substitutions, property.GetMethod, property.SetMethod);
            }
            else if (symbol is IEventSymbol @event)
            {
                VisitMethods(substitutions, @event.AddMethod, @event.RemoveMethod);
            }
            else if (symbol is IFieldSymbol { ContainingType.IsGenericType: true } field)
            {
                VisitGenericField(field, substitutions);
            }
        }
    }

    private static bool IsSymbolReference(SyntaxNode node)
        => node is SimpleNameSyntax or InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax or ConstructorInitializerSyntax or
            PrimaryConstructorBaseTypeSyntax or MemberAccessExpressionSyntax or MemberBindingExpressionSyntax or ElementAccessExpressionSyntax or
            ElementBindingExpressionSyntax;

    private void AddType(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol { IsAbstract: false, IsUnboundGenericType: false } named)
        {
            return;
        }
        if (ContainsTypeParameter(named))
        {
            if (templates.IsOption(named))
            {
                optionTemplates.Add(named);
            }
            if (!collectTemplates)
            {
                return;
            }
        }
        if (!types.Add(named) ||
            named.DeclaringSyntaxReferences.Length == 0 && !templates.HasExports(named.ContainingAssembly!))
        {
            return;
        }

        var arguments = ContainingArguments(named, new TypeSubstitutions(SymbolEqualityComparer.Default));
        VisitMemberTemplates(named.OriginalDefinition, arguments);
        foreach (var contract in DispatchContracts(named).Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default))
        {
            var dispatch = GetDispatch(contract);
            dispatch.Implementations.Add(named);
            foreach (var call in dispatch.Calls.ToArray())
            {
                VisitImplementations(named, call);
            }
        }
        VisitCallbacks(named);
    }

    private ITypeSymbol Substitute(ITypeSymbol type, TypeSubstitutions substitutions)
    {
        if (type is ITypeParameterSymbol parameter)
        {
            return substitutions.TryGetValue(parameter, out var argument) ? argument : parameter;
        }
        if (type is IArrayTypeSymbol array)
        {
            return compilation.CreateArrayTypeSymbol(Substitute(array.ElementType, substitutions), array.Rank);
        }
        if (type is not INamedTypeSymbol named || !ContainsTypeParameter(named))
        {
            return type;
        }

        var definition = named.ConstructedFrom;
        if (named.ContainingType is not null)
        {
            var containing = (INamedTypeSymbol)Substitute(named.ContainingType, substitutions);
            definition = containing.GetTypeMembers(named.Name, named.Arity)
                .First(candidate => SymbolEqualityComparer.Default.Equals(candidate.OriginalDefinition, named.OriginalDefinition));
        }
        return named.Arity == 0 ? definition : definition.Construct([.. named.TypeArguments.Select(argument => Substitute(argument, substitutions))]);
    }

    internal static bool ContainsTypeParameter(ITypeSymbol type)
    {
        return type switch
        {
            ITypeParameterSymbol => true,
            IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType),
            INamedTypeSymbol named => named.TypeArguments.Any(ContainsTypeParameter) ||
                named.ContainingType is not null && ContainsTypeParameter(named.ContainingType),
            _ => false,
        };
    }
}
