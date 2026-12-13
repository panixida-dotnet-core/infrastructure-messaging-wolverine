using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Behaviors;

public sealed partial class RequestBehaviorMetadataGeneratorTests
{
    [Theory(DisplayName = "Event behaviors bind to the actual event handler through generated metadata")]
    [InlineData("EventBefore")]
    [InlineData("EventAfter")]
    [InlineData("EventFinally")]
    public void GeneratorShouldBindEventBehaviors(string behaviorName)
    {
        var source = Generate(Source + """
            public record Event : PANiXiDA.Core.Domain.DomainEvents.DomainEvent;
            public interface IMarked;
            public sealed class PublicEventHandler : PANiXiDA.Core.Application.Messaging.EventBus.Handlers.IEventHandler<Event>
            {
                public Task HandleAsync(Event message, CancellationToken token) => Task.CompletedTask;
            }
            public sealed class MarkedEventHandler : PANiXiDA.Core.Application.Messaging.EventBus.Handlers.IEventHandler<Event>, IMarked
            {
                public Task HandleAsync(Event message, CancellationToken token) => Task.CompletedTask;
            }
            public sealed class EventBefore<TMessage, TResult, THandler> : IBeforeMessageBehavior<TMessage>
                where TMessage : PANiXiDA.Core.Domain.DomainEvents.DomainEvent where TResult : Result
                where THandler : PANiXiDA.Core.Application.Messaging.EventBus.Handlers.IEventHandler<TMessage>, IMarked
            {
                public Task<Result> BeforeAsync(TMessage message, CancellationToken token) => Task.FromResult(Result.Success());
            }
            public sealed class EventAfter<TMessage, TResult, THandler> : IAfterMessageBehavior<TMessage, TResult>
                where TMessage : PANiXiDA.Core.Domain.DomainEvents.DomainEvent where TResult : Result
                where THandler : PANiXiDA.Core.Application.Messaging.EventBus.Handlers.IEventHandler<TMessage>, IMarked
            {
                public Task AfterAsync(TMessage message, TResult result, CancellationToken token) => Task.CompletedTask;
            }
            public sealed class EventFinally<TMessage, TResult, THandler> : IFinallyMessageBehavior<TMessage, TResult>
                where TMessage : PANiXiDA.Core.Domain.DomainEvents.DomainEvent where TResult : Result
                where THandler : PANiXiDA.Core.Application.Messaging.EventBus.Handlers.IEventHandler<TMessage>, IMarked
            {
                public Task<Result?> FinallyAsync(TMessage message, TResult? result, System.Exception? exception, CancellationToken token)
                    => Task.FromResult<Result?>(result);
            }
            """);

        var bindings = source.Split('\n').Where(line => line.Contains(
            $"RegisterBinding(typeof(global::{behaviorName}<,,>), typeof(global::Event),")).ToArray();
        bindings.Length.ShouldBe(2);
        bindings.Single(line => line.EndsWith(", typeof(global::PublicEventHandler));", StringComparison.Ordinal))
            .ShouldContain(", null, typeof(global::PublicEventHandler)");
        bindings.Single(line => line.EndsWith(", typeof(global::MarkedEventHandler));", StringComparison.Ordinal))
            .ShouldContain($", typeof(global::{behaviorName}<global::Event, global::PANiXiDA.Core.ResultPattern.Result, global::MarkedEventHandler>)");
        source.ShouldContain("RegisterMessage(typeof(global::Event), false)");
        source.ShouldContain("RegisterMessage(typeof(global::Request), true)");
    }

    [Theory(DisplayName = "Convention handlers receive generated bindings without runtime generic construction")]
    [InlineData("static ", "null", "Handle")]
    [InlineData("static ", "null", "Consume")]
    [InlineData("static ", "null", "ConsumeAsync")]
    [InlineData("", "typeof(global::HandlerBefore<global::Event, global::PANiXiDA.Core.ResultPattern.Result, global::ConventionHandler>)", "Handle")]
    public void GeneratorShouldBindConventionHandlers(string modifier, string expectedBinding, string methodName)
    {
        var source = Generate(Source + $$"""
            public record Event : PANiXiDA.Core.Domain.DomainEvents.DomainEvent;
            public {{modifier}}class ConventionHandler
            {
                public {{modifier}}string {{methodName}}(Event message) => "mapped";
            }
            public sealed class HandlerBefore<TMessage, TResult, THandler> : IBeforeMessageBehavior<TMessage>
                where TMessage : PANiXiDA.Core.Domain.Abstractions.IMessage where TResult : Result
            {
                public Task<Result> BeforeAsync(TMessage message, CancellationToken token) => Task.FromResult(Result.Success());
            }
            """);

        source.ShouldContain($"RegisterBinding(typeof(global::HandlerBefore<,,>), typeof(global::Event), typeof(global::PANiXiDA.Core.ResultPattern.Result), typeof(global::PANiXiDA.Core.Application.Messaging.Behaviors.Abstractions.IBeforeMessageBehavior<>), {expectedBinding}, typeof(global::ConventionHandler));");
    }

    [Theory(DisplayName = "Message behavior bindings use the actual handler only when the implementation requires it")]
    [InlineData("HandlerBefore", false)]
    [InlineData("HandlerBefore", true)]
    [InlineData("HandlerAfter", false)]
    [InlineData("HandlerAfter", true)]
    [InlineData("HandlerFinally", false)]
    [InlineData("HandlerFinally", true)]
    public void Generator_Should_BindHandlerAwareBehaviors_When_MessageBehaviorStageIsUsed(string behaviorName, bool closed)
    {
        var source = Generate(Source + """
            public interface ITransactionalHandler;
            public sealed class PublicHandler : PANiXiDA.Core.Application.Messaging.Mediator.Handlers.ICommandHandler<Request, Result>
            {
                public Task<Result> HandleAsync(Request message, CancellationToken token) => Task.FromResult(Result.Success());
            }
            public sealed class TransactionalHandler : PANiXiDA.Core.Application.Messaging.Mediator.Handlers.ICommandHandler<Request, Result>,
                ITransactionalHandler
            {
                public Task<Result> HandleAsync(Request message, CancellationToken token) => Task.FromResult(Result.Success());
            }
            public sealed class OtherTransactionalHandler : PANiXiDA.Core.Application.Messaging.Mediator.Handlers.ICommandHandler<Request, Result>,
                ITransactionalHandler
            {
                public Task<Result> HandleAsync(Request message, CancellationToken token) => Task.FromResult(Result.Success());
            }
            public sealed class HandlerBefore<TRequest, TResult, THandler> : IBeforeMessageBehavior<TRequest>
                where TRequest : IRequest<TResult> where TResult : Result
                where THandler : PANiXiDA.Core.Application.Messaging.Mediator.Handlers.IRequestHandler<TRequest, TResult>, ITransactionalHandler
            {
                public Task<Result> BeforeAsync(TRequest message, CancellationToken token) => Task.FromResult(Result.Success());
            }
            public sealed class HandlerAfter<TRequest, TResult, THandler> : IAfterMessageBehavior<TRequest, TResult>
                where TRequest : IRequest<TResult> where TResult : Result
                where THandler : PANiXiDA.Core.Application.Messaging.Mediator.Handlers.IRequestHandler<TRequest, TResult>, ITransactionalHandler
            {
                public Task AfterAsync(TRequest message, TResult result, CancellationToken token) => Task.CompletedTask;
            }
            public sealed class HandlerFinally<TRequest, TResult, THandler> : IFinallyMessageBehavior<TRequest, TResult>
                where TRequest : IRequest<TResult> where TResult : Result
                where THandler : PANiXiDA.Core.Application.Messaging.Mediator.Handlers.IRequestHandler<TRequest, TResult>, ITransactionalHandler
            {
                public Task<Result?> FinallyAsync(TRequest message, TResult? result, System.Exception? exception, CancellationToken token)
                    => Task.FromResult<Result?>(result);
            }
            public static class Registrations
            {
                public static System.Type Before => typeof(HandlerBefore<Request, Result, TransactionalHandler>);
                public static System.Type After => typeof(HandlerAfter<Request, Result, TransactionalHandler>);
                public static System.Type Finally => typeof(HandlerFinally<Request, Result, TransactionalHandler>);
            }
            """);
        var closedName = $"{behaviorName}<global::Request, global::PANiXiDA.Core.ResultPattern.Result, global::TransactionalHandler>";
        var registeredName = closed ? closedName : $"{behaviorName}<,,>";
        var bindings = source.Split('\n').Where(line => line.Contains(
            $"RegisterBinding(typeof(global::{registeredName}), typeof(global::Request),")).ToArray();

        bindings.Length.ShouldBe(3);
        bindings.Single(line => line.EndsWith(", typeof(global::PublicHandler));", StringComparison.Ordinal))
            .ShouldContain(", null, typeof(global::PublicHandler)");
        bindings.Single(line => line.EndsWith(", typeof(global::TransactionalHandler));", StringComparison.Ordinal))
            .ShouldContain($", typeof(global::{closedName}), typeof(global::TransactionalHandler)");
        bindings.Single(line => line.EndsWith(", typeof(global::OtherTransactionalHandler));", StringComparison.Ordinal))
            .ShouldContain(closed
                ? ", null, typeof(global::OtherTransactionalHandler)"
                : $", typeof(global::{behaviorName}<global::Request, global::PANiXiDA.Core.ResultPattern.Result, global::OtherTransactionalHandler>), typeof(global::OtherTransactionalHandler)");
        var independentBindings = source.Split('\n').Where(line => line.Contains(
            "RegisterBinding(typeof(global::Behavior<,>), typeof(global::Request),")).ToArray();
        independentBindings.ShouldHaveSingleItem().ShouldEndWith(
            "typeof(global::Behavior<global::Request, global::PANiXiDA.Core.ResultPattern.Result>));");
    }

    [Fact(DisplayName = "Before bindings use the concrete handler and skip authorization only for unprotected handlers")]
    public void GeneratorShouldBindAuthorizationToActualHandler()
    {
        var source = Generate(Source + """
            public sealed class PublicHandler : PANiXiDA.Core.Application.Messaging.Mediator.Handlers.ICommandHandler<Request, Result>
            {
                public Task<Result> HandleAsync(Request message, CancellationToken token) => Task.FromResult(Result.Success());
            }
            public sealed class ProtectedHandler : PANiXiDA.Core.Application.Messaging.Mediator.Handlers.ICommandHandler<Request, Result>,
                PANiXiDA.Core.Application.Authentication.Abstractions.IRequireAuthorization
            {
                public Task<Result> HandleAsync(Request message, CancellationToken token) => Task.FromResult(Result.Success());
            }
            """);

        var bindings = source.Split('\n').Where(line =>
            line.Contains("RegisterBinding(typeof(global::PANiXiDA.Core.Application.Messaging.Mediator.Behaviors.AuthorizationBehavior<,,>)") &&
            line.Contains("typeof(global::Request),"))
            .ToArray();

        bindings.Length.ShouldBe(2);
        bindings.Single(line => line.Contains("typeof(global::PublicHandler)"))
            .ShouldContain(", null, typeof(global::PublicHandler)");
        bindings.Single(line => line.Contains("typeof(global::ProtectedHandler)"))
            .ShouldContain("AuthorizationBehavior<global::Request, global::PANiXiDA.Core.ResultPattern.Result, global::ProtectedHandler>");
    }

    [Fact(DisplayName = "Closed message-only before behaviors do not require handler bindings")]
    public void GeneratorShouldBindClosedMessageOnlyBeforeBehavior()
    {
        var source = Generate(Source + """
            public class FirstHandler : PANiXiDA.Core.Application.Messaging.Mediator.Handlers.ICommandHandler<Request, Result>
            {
                public Task<Result> HandleAsync(Request message, CancellationToken token) => Task.FromResult(Result.Success());
            }
            public sealed class SecondHandler : FirstHandler;
            public sealed class ClosedBefore : IBeforeMessageBehavior<Request>
            {
                public Task<Result> BeforeAsync(Request message, CancellationToken token) => Task.FromResult(Result.Success());
            }
            """);

        var bindings = source.Split('\n').Where(line =>
            line.Contains("RegisterBinding(typeof(global::ClosedBefore), typeof(global::Request),"))
            .ToArray();

        bindings.ShouldHaveSingleItem().ShouldEndWith(
            ", typeof(global::ClosedBefore));");
    }

    [Theory(DisplayName = "Before bindings infer missing result parameters from the message contract")]
    [InlineData("MessageBefore", "<>", "<global::TypedRequest>")]
    [InlineData("RequestBefore", "<,>", "<global::TypedRequest, global::PANiXiDA.Core.ResultPattern.Result<global::System.Int32>>")]
    public void GeneratorShouldBindBeforeBehaviorsWithoutHandlerParameters(string behaviorName, string openArguments, string closedArguments)
    {
        var source = Generate(Source + """
            public sealed record TypedRequest : ICommand<Result<int>>;
            public sealed class MessageBefore<TMessage> : IBeforeMessageBehavior<TMessage>
                where TMessage : PANiXiDA.Core.Domain.Abstractions.IMessage
            {
                public Task<Result> BeforeAsync(TMessage message, CancellationToken token) => Task.FromResult(Result.Success());
            }
            public sealed class RequestBefore<TMessage, TResult> : IBeforeMessageBehavior<TMessage>
                where TMessage : IRequest<TResult> where TResult : Result
            {
                public Task<Result> BeforeAsync(TMessage message, CancellationToken token) => Task.FromResult(Result.Success());
            }
            """);

        source.ShouldContain($"RegisterBinding(typeof(global::{behaviorName}{openArguments}), typeof(global::TypedRequest), typeof(global::PANiXiDA.Core.ResultPattern.Result<global::System.Int32>), typeof(global::PANiXiDA.Core.Application.Messaging.Behaviors.Abstractions.IBeforeMessageBehavior<>), typeof(global::{behaviorName}{closedArguments}));");
    }
}
