using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Behaviors;

public sealed partial class RequestBehaviorMetadataGenerator
{
    private const string HandlerContract = ApplicationAssembly + ".Messaging.Mediator.Handlers.IRequestHandler`2";
    private const string EventHandlerContract = ApplicationAssembly + ".Messaging.EventBus.Handlers.IEventHandler`1";
    private const string HandleMethod = "Handle";
    private const string HandleAsyncMethod = "HandleAsync";
    private const string ConsumeMethod = "Consume";
    private const string ConsumeAsyncMethod = "ConsumeAsync";

    private const string RegisterBindingMethod = "RegisterBinding";
    private const string RegisterBehaviorMethod = "RegisterBehavior";

    private const int HandlerAwareArity = 3;

    private static void AddBindings(
        CSharpCompilation compilation,
        SortedSet<string> registrations,
        INamedTypeSymbol[] behaviors,
        INamedTypeSymbol[] contracts,
        HashSet<(INamedTypeSymbol Request, INamedTypeSymbol Result)> pairs,
        HashSet<INamedTypeSymbol> types,
        CancellationToken token)
    {
        var handlerContract = compilation.GetTypeByMetadataName(HandlerContract);
        var eventHandlerContract = compilation.GetTypeByMetadataName(EventHandlerContract);
        var resultBase = compilation.GetTypeByMetadataName(ResultName);
        var messageContract = compilation.GetTypeByMetadataName(MessageContract)!;
        var requestContract = compilation.GetTypeByMetadataName(RequestContract);
        var handlers = types.Where(type => !HasTypeParameter(type) && (!type.IsAbstract || type.IsStatic))
            .Select(type => (Type: type, Messages: NativeMessageParameters(compilation, type, messageContract).ToArray()))
            .Where(handler => handler.Messages.Length > 0 || handler.Type.AllInterfaces.Any(contract =>
                SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, handlerContract) ||
                SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, eventHandlerContract)))
            .OrderBy(handler => TypeName(handler.Type), StringComparer.Ordinal)
            .ToArray();

        foreach (var pair in pairs
                     .OrderBy(pair => TypeName(pair.Request), StringComparer.Ordinal)
                     .ThenBy(pair => TypeName(pair.Result), StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            if (!CanReference(compilation, pair.Request) || !CanReference(compilation, pair.Result))
            {
                continue;
            }

            var isRequest = pair.Request.AllInterfaces.Any(contract =>
                SymbolEqualityComparer.Default.Equals(contract.OriginalDefinition, requestContract));
            var matchingHandlers = handlers.Where(handler => handler.Type.AllInterfaces.Any(item =>
                SymbolEqualityComparer.Default.Equals(item.OriginalDefinition, handlerContract) &&
                    IsAssignable(compilation, pair.Request, item.TypeArguments[0]) &&
                    SymbolEqualityComparer.Default.Equals(pair.Result, item.TypeArguments[1]) ||
                SymbolEqualityComparer.Default.Equals(item.OriginalDefinition, eventHandlerContract) &&
                    IsAssignable(compilation, pair.Request, item.TypeArguments[0]) &&
                    SymbolEqualityComparer.Default.Equals(pair.Result, resultBase)) ||
                !isRequest && handler.Messages.Any(message => IsAssignable(compilation, pair.Request, message)))
                .Select(handler => handler.Type)
                .ToArray();

            foreach (var behavior in behaviors)
            {
                AddBehaviorBindings(compilation, registrations, behavior, pair, contracts, matchingHandlers);
            }
        }
    }

    private static IEnumerable<INamedTypeSymbol> NativeMessageParameters(
        CSharpCompilation compilation,
        INamedTypeSymbol type,
        INamedTypeSymbol messageContract)
    {
        return type.GetMembers().OfType<IMethodSymbol>()
            .Where(method => method.MethodKind == MethodKind.Ordinary && !method.IsImplicitlyDeclared && !method.IsGenericMethod)
            .Where(method => method.Name is HandleMethod or HandleAsyncMethod or ConsumeMethod or ConsumeAsyncMethod)
            .SelectMany(method => method.Parameters)
            .Select(parameter => parameter.Type)
            .OfType<INamedTypeSymbol>()
            .Where(parameter => IsAssignable(compilation, parameter, messageContract));
    }

    private static void AddBehaviorBindings(
        CSharpCompilation compilation,
        SortedSet<string> registrations,
        INamedTypeSymbol behavior,
        (INamedTypeSymbol Request, INamedTypeSymbol Result) pair,
        INamedTypeSymbol[] contracts,
        INamedTypeSymbol[] handlers)
    {
        foreach (var contract in contracts.Where(contract => behavior.AllInterfaces.Any(item =>
                     SymbolEqualityComparer.Default.Equals(item.OriginalDefinition, contract))))
        {
            if (behavior.Arity != HandlerAwareArity)
            {
                AddBinding(compilation, registrations, behavior, pair, contracts, contract, null);
                continue;
            }

            foreach (var handler in handlers)
            {
                AddBinding(compilation, registrations, behavior, pair, contracts, contract, handler);
            }
        }
    }

    private static void AddBinding(
        CSharpCompilation compilation,
        SortedSet<string> registrations,
        INamedTypeSymbol behavior,
        (INamedTypeSymbol Request, INamedTypeSymbol Result) pair,
        INamedTypeSymbol[] contracts,
        INamedTypeSymbol contract,
        INamedTypeSymbol? handler)
    {
        INamedTypeSymbol[] arguments = (behavior.Arity, handler) switch
        {
            (1, _) => [pair.Request],
            (_, { } actualHandler) => [pair.Request, pair.Result, actualHandler],
            _ => [pair.Request, pair.Result]
        };
        var closed = handler is { IsStatic: true } ? null : Close(compilation, behavior, arguments);
        var supported = closed is not null &&
            (handler is null || closed.Arity != HandlerAwareArity || SymbolEqualityComparer.Default.Equals(handler, closed.TypeArguments[2])) &&
            closed.AllInterfaces.Any(item =>
                SymbolEqualityComparer.Default.Equals(item.OriginalDefinition, contract) &&
                IsAssignable(compilation, pair.Request, item.TypeArguments[0]) &&
                (contract.Arity == 1 || IsAssignable(compilation, pair.Result, item.TypeArguments[1])));
        if (supported)
        {
            AddBehavior(registrations, closed!, contracts);
        }

        var closedArgument = supported ? $"typeof({TypeName(closed!)})" : "null";
        var registration = new StringBuilder()
                .Append(RegisterBindingMethod).Append("(typeof(")
                .Append(TypeName(behavior))
                .Append("), typeof(")
                .Append(TypeName(pair.Request))
                .Append("), typeof(")
                .Append(TypeName(pair.Result))
                .Append("), typeof(")
                .Append(TypeName(contract))
                .Append("), ")
                .Append(closedArgument);
        if (handler is not null)
        {
            registration.Append(", typeof(").Append(TypeName(handler)).Append(')');
        }

        registrations.Add(registration.Append(");").ToString());
    }

    private static void AddBehavior(
        SortedSet<string> registrations,
        INamedTypeSymbol type,
        INamedTypeSymbol[] contracts)
    {
        var constructors = type.InstanceConstructors
            .Where(constructor => constructor.DeclaredAccessibility == Accessibility.Public)
            .ToArray();
        var supported = type.AllInterfaces
            .Where(contract => IsContract(contract, contracts))
            .Select(contract => $"typeof({TypeName(contract.OriginalDefinition)})")
            .Distinct()
            .OrderBy(name => name, StringComparer.Ordinal);
        var parameters = constructors.Length == 1 && !HasTypeParameter(type) && !type.IsUnboundGenericType
            ? string.Join(", ", constructors[0].Parameters.Select(parameter => $"typeof({TypeName(parameter.Type)})"))
            : string.Empty;
        var registration = new StringBuilder()
            .Append(RegisterBehaviorMethod).Append("(typeof(")
            .Append(TypeName(type))
            .Append("), ")
            .Append(constructors.Length)
            .Append(", new global::System.Type[] { ")
            .Append(string.Join(", ", supported))
            .Append(" }, new global::System.Type[] { ")
            .Append(parameters)
            .Append(" });");
        registrations.Add(registration.ToString());
    }
}
