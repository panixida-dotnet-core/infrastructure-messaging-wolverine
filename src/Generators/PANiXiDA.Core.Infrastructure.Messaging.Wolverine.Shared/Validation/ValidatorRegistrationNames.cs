namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared.Validation;

internal static class ValidatorRegistrationNames
{
    internal const string ValidatorContract = "FluentValidation.IValidator`1";
    internal const string Registry = WolverineConventions.GenerationNamespace + ".ValidatorRegistry";
    internal const string RegisterMethod = "Register";
    internal const string HintName = "ValidatorRegistrations.g.cs";
}
