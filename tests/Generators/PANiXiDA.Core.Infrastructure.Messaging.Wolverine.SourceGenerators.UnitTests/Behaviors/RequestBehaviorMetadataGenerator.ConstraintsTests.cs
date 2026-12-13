using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Behaviors;

public sealed partial class RequestBehaviorMetadataGeneratorTests
{
    [Fact(DisplayName = "Metadata generator preserves reference, value, unmanaged, and constructor constraints")]
    public void GeneratorShouldPreserveGenericConstraints()
    {
        var source = Generate(Source + """
            public sealed class DefaultRequest : IRequest<Result>;
            public abstract class AbstractRequest : IRequest<Result>;
            public sealed class PrivateConstructorRequest : IRequest<Result>
            {
                private PrivateConstructorRequest() {}
            }
            public struct ValueRequest : IRequest<Result>;
            public struct ManagedValueRequest : IRequest<Result> { public string Value; }
            public class ReferenceBehavior<TRequest, TResult> : Behavior<TRequest, TResult>
                where TRequest : class, IRequest<TResult> where TResult : Result
            {
                public ReferenceBehavior() : base(new Dependency()) {}
            }
            public class ValueBehavior<TRequest, TResult> : Behavior<TRequest, TResult>
                where TRequest : struct, IRequest<TResult> where TResult : Result
            {
                public ValueBehavior() : base(new Dependency()) {}
            }
            public class UnmanagedBehavior<TRequest, TResult> : Behavior<TRequest, TResult>
                where TRequest : unmanaged, IRequest<TResult> where TResult : Result
            {
                public UnmanagedBehavior() : base(new Dependency()) {}
            }
            public class WrongArityBehavior<TRequest> : Behavior<TRequest, Result> where TRequest : IRequest<Result>
            {
                public WrongArityBehavior() : base(new Dependency()) {}
            }
            """);

        source.ShouldContain("typeof(global::ReferenceBehavior<global::DefaultRequest, global::PANiXiDA.Core.ResultPattern.Result>)");
        source.ShouldNotContain("typeof(global::ReferenceBehavior<global::ValueRequest,");
        source.ShouldContain("typeof(global::UnmanagedBehavior<global::ValueRequest, global::PANiXiDA.Core.ResultPattern.Result>)");
        source.ShouldNotContain("typeof(global::UnmanagedBehavior<global::ManagedValueRequest,");
        source.ShouldContain("typeof(global::NeedsDefaultConstructor<global::DefaultRequest, global::PANiXiDA.Core.ResultPattern.Result>)");
        source.ShouldNotContain("typeof(global::NeedsDefaultConstructor<global::AbstractRequest,");
        source.ShouldNotContain("typeof(global::NeedsDefaultConstructor<global::PrivateConstructorRequest,");
        source.ShouldContain("typeof(global::WrongArityBehavior<>), typeof(global::DefaultRequest)");
    }

    [Theory(DisplayName = "Metadata generator substitutes type parameters throughout compound constraints")]
    [InlineData("TResult[]", "Result[]", "Result[,]")]
    [InlineData("TResult[,]", "Result[,]", "Result[]")]
    [InlineData("TResult[][]", "Result[][]", "Result[,]")]
    [InlineData(
        "System.Collections.Generic.List<TResult[]>",
        "System.Collections.Generic.List<Result[]>",
        "System.Collections.Generic.List<Result[,]>")]
    [InlineData("(TResult[], int)", "(Result[], int)", "(Result[,], int)")]
    [InlineData(
        "ConstraintContainer<TResult>.Nested",
        "ConstraintContainer<Result>.Nested",
        "ConstraintContainer<string>.Nested")]
    [InlineData(
        "ConstraintContainer<TResult[]>.Nested<TResult[,]>",
        "ConstraintContainer<Result[]>.Nested<Result[,]>",
        "ConstraintContainer<Result[]>.Nested<Result[]>")]
    public void GeneratorShouldSubstituteCompoundConstraints(
        string constraintType,
        string matchingType,
        string nonMatchingType)
    {
        var input = Source + $$"""
            public interface IConstraint<T>;
            public class ConstraintContainer<T>
            {
                public class Nested;
                public class Nested<TItem>;
            }
            public sealed class MatchingRequest : IRequest<Result>, IConstraint<{{matchingType}}>;
            public sealed class NonMatchingRequest : IRequest<Result>, IConstraint<{{nonMatchingType}}>;
            public class ConstrainedBehavior<TRequest, TResult> : Behavior<TRequest, TResult>
                where TRequest : IRequest<TResult>, IConstraint<{{constraintType}}>
                where TResult : Result
            {
                public ConstrainedBehavior() : base(new Dependency()) {}
            }
            """;

        var source = Generate(input);

        var bindings = source.Split('\n')
            .Where(line => line.Contains("RegisterBinding(typeof(global::ConstrainedBehavior<,>)"))
            .ToArray();
        var matchingBinding = bindings.Single(line => line.Contains("typeof(global::MatchingRequest)"));
        matchingBinding.ShouldEndWith(
            "typeof(global::ConstrainedBehavior<global::MatchingRequest, global::PANiXiDA.Core.ResultPattern.Result>));");
        var nonMatchingBinding = bindings.Single(line => line.Contains("typeof(global::NonMatchingRequest)"));
        nonMatchingBinding.ShouldEndWith(", null);");
    }

    [Theory(DisplayName = "Metadata generator tolerates invalid compound constraints during editing")]
    [InlineData("dynamic")]
    [InlineData("TResult*")]
    public void GeneratorShouldTolerateInvalidConstraintsDuringEditing(string constraintType)
    {
        var input = Source + $$"""
            public interface IConstraint<T>;
            public class IncompleteBehavior<TRequest, TResult> : Behavior<TRequest, TResult>
                where TRequest : IRequest<TResult>, IConstraint<{{constraintType}}>
                where TResult : Result
            {
                public IncompleteBehavior() : base(new Dependency()) {}
            }
            """;

        var source = Generate(input, requireValidCompilation: false);

        source.ShouldContain("RegisterBinding(typeof(global::IncompleteBehavior<,>), typeof(global::Request)");
        source.ShouldContain("typeof(global::Behavior<global::Request, global::PANiXiDA.Core.ResultPattern.Result>)");
    }
}
