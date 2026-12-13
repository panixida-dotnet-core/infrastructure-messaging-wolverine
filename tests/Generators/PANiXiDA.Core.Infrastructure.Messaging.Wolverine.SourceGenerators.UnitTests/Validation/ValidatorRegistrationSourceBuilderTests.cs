using System.Runtime.CompilerServices;

using FluentValidation;

using Microsoft.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Generation;

using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Validation.ValidatorRegistrationGeneratorTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Validation;

public sealed class ValidatorRegistrationSourceBuilderTests
{
    private const string DependencyName = "Dependency";
    private const string AlphaValidatorType = "AlphaValidator";
    private const string StructValidatorType = "StructValidator";
    private const string ValidatorType = "Validator";

    [Fact(DisplayName = "Generated registrations preserve FluentValidation service descriptors")]
    public void GeneratorShouldPreserveScannerDescriptors()
    {
        var module = Compile(Source);
        var expected = new ServiceCollection();
        expected.AddValidatorsFromAssembly(module.Assembly, includeInternalTypes: true);
        var actual = new ServiceCollection();

        ValidatorRegistry.AddValidators(actual, [module.Assembly, module.Assembly]);
        ValidatorRegistry.AddValidators(actual, [module.Assembly]);

        static string describe(ServiceDescriptor descriptor) =>
            $"{descriptor.ServiceType}|{descriptor.ImplementationType}|{descriptor.Lifetime}";
        actual.Select(describe).Order().ShouldBe(expected.Select(describe).Order());
        actual.Count.ShouldBe(8);
    }

    [Fact(DisplayName = "Generated validators preserve scoped activation, dependencies, and validation rules")]
    public void GeneratorShouldPreserveScopedActivationAndValidation()
    {
        var module = Compile(Source);
        var dependency = module.Assembly.GetType(DependencyName, throwOnError: true)!;
        var validator = module.Assembly.GetType(AlphaValidatorType, throwOnError: true)!;
        var services = new ServiceCollection();
        services.AddScoped(dependency);
        ValidatorRegistry.AddValidators(services, [module.Assembly]);
        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        var validators = first.ServiceProvider.GetServices<IValidator<string>>().ToArray();

        validators.Length.ShouldBe(2);
        validators[0].ShouldBeSameAs(first.ServiceProvider.GetServices<IValidator<string>>().First());
        validators[0].ShouldNotBeSameAs(second.ServiceProvider.GetServices<IValidator<string>>().First());
        validators[0].ShouldNotBeSameAs(first.ServiceProvider.GetRequiredService(validator));
        validator.GetProperty(DependencyName)!.GetValue(validators[0])
            .ShouldBeSameAs(first.ServiceProvider.GetRequiredService(dependency));
        validators[1].Validate("").IsValid.ShouldBeFalse();
        validators[1].Validate("valid").IsValid.ShouldBeTrue();
    }

    [Theory(DisplayName = "Value-type validators preserve scanner descriptors, scoped activation, and validation")]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratorShouldPreserveValueTypeValidators(bool referenced)
    {
        var module = Compile("""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using FluentValidation;
            using FluentValidation.Results;
            public sealed class Dependency;
            public readonly struct StructValidator : IValidator<string>
            {
                private readonly InlineValidator<string> validator;
                public Dependency Dependency { get; }

                public StructValidator(Dependency dependency)
                {
                    Dependency = dependency;
                    validator = new InlineValidator<string>();
                    validator.RuleFor(value => value).NotEmpty();
                }

                public ValidationResult Validate(string value) => validator.Validate(value);
                public Task<ValidationResult> ValidateAsync(string value, CancellationToken token = default)
                    => validator.ValidateAsync(value, token);
                public ValidationResult Validate(IValidationContext context) => ((IValidator)validator).Validate(context);
                public Task<ValidationResult> ValidateAsync(IValidationContext context, CancellationToken token = default)
                    => ((IValidator)validator).ValidateAsync(context, token);
                public IValidatorDescriptor CreateDescriptor() => validator.CreateDescriptor();
                public bool CanValidateInstancesOfType(Type type) => ((IValidator)validator).CanValidateInstancesOfType(type);
            }
            """, generate: !referenced, includeAdapter: !referenced);
        if (referenced)
        {
            var host = Compile("public static class Host;", references: [module.Reference]);
            RuntimeHelpers.RunModuleConstructor(host.Assembly.ManifestModule.ModuleHandle);
        }

        var dependency = module.Assembly.GetType(DependencyName, throwOnError: true)!;
        var validatorType = module.Assembly.GetType(StructValidatorType, throwOnError: true)!;
        var expected = new ServiceCollection();
        expected.AddValidatorsFromAssembly(module.Assembly);
        expected.Count.ShouldBe(2);
        var actual = new ServiceCollection();

        ValidatorRegistry.AddValidators(actual, [module.Assembly, module.Assembly]);
        ValidatorRegistry.AddValidators(actual, [module.Assembly]);

        actual.Select(item => (item.ServiceType, item.ImplementationType, item.Lifetime))
            .ShouldBe(expected.Select(item => (item.ServiceType, item.ImplementationType, item.Lifetime)));
        foreach (var services in new[] { expected, actual })
        {
            services.AddScoped(dependency);
            using var provider = services.BuildServiceProvider(validateScopes: true);
            using var first = provider.CreateScope();
            using var second = provider.CreateScope();
            var validator = first.ServiceProvider.GetRequiredService<IValidator<string>>();
            var self = first.ServiceProvider.GetRequiredService(validatorType);

            validator.GetType().ShouldBe(validatorType);
            validator.ShouldBeSameAs(first.ServiceProvider.GetRequiredService<IValidator<string>>());
            validator.ShouldNotBeSameAs(second.ServiceProvider.GetRequiredService<IValidator<string>>());
            self.ShouldBeSameAs(first.ServiceProvider.GetRequiredService(validatorType));
            self.ShouldNotBeSameAs(second.ServiceProvider.GetRequiredService(validatorType));
            validator.ShouldNotBeSameAs(self);
            validatorType.GetProperty(DependencyName)!.GetValue(validator)
                .ShouldBeSameAs(first.ServiceProvider.GetRequiredService(dependency));
            validator.Validate("").IsValid.ShouldBeFalse();
            validator.Validate("valid").IsValid.ShouldBeTrue();
        }
    }

    [Fact(DisplayName = "Generated registrations preserve the scanner contract for validators with multiple interfaces")]
    public void GeneratorShouldPreserveFirstValidatorContract()
    {
        var module = Compile("""
            using System.Threading;
            using System.Threading.Tasks;
            using FluentValidation;
            using FluentValidation.Results;
            public sealed class MultipleValidator : AbstractValidator<string>, IValidator<int>
            {
                ValidationResult IValidator<int>.Validate(int value) => new();
                Task<ValidationResult> IValidator<int>.ValidateAsync(int value, CancellationToken token)
                    => Task.FromResult(new ValidationResult());
            }
            """);
        var expected = new ServiceCollection();
        expected.AddValidatorsFromAssembly(module.Assembly);
        var actual = new ServiceCollection();

        ValidatorRegistry.AddValidators(actual, [module.Assembly]);

        actual.Select(item => item.ServiceType).ShouldBe(expected.Select(item => item.ServiceType));
    }

    [Fact(DisplayName = "Generated registrations preserve existing self registrations and validator implementations")]
    public void GeneratorShouldPreserveExplicitRegistrations()
    {
        var module = Compile("using FluentValidation; public sealed class Validator : AbstractValidator<string>;");
        var validator = module.Assembly.GetType(ValidatorType, throwOnError: true)!;
        var services = new ServiceCollection();
        services.AddSingleton(validator);
        services.AddTransient(typeof(IValidator<string>), validator);

        ValidatorRegistry.AddValidators(services, [module.Assembly]);

        services.Count.ShouldBe(2);
        services.Single(item => item.ServiceType == validator).Lifetime.ShouldBe(ServiceLifetime.Singleton);
        services.Single(item => item.ServiceType == typeof(IValidator<string>)).Lifetime.ShouldBe(ServiceLifetime.Transient);
    }

    [Fact(DisplayName = "Validator callbacks can register before assembly manifests and survive inaccessible entries")]
    public void RegistryShouldAcceptCallbacksBeforeAssemblyManifests()
    {
        var module = Compile("public static class Module;", generate: false);
        var services = new ServiceCollection();
        ValidatorRegistry.Register(module.Assembly, module.Assembly.FullName!, ValidatorType, null);
        ValidatorRegistry.Register(module.Assembly, module.Assembly.FullName!, ValidatorType, collection =>
            collection.AddSingleton("registered"));
        ValidatorRegistry.Register(module.Assembly, module.Assembly.FullName!, ValidatorType, null);

        ValidatorRegistry.AddValidators(services, [module.Assembly]);

        services.ShouldHaveSingleItem().ImplementationInstance.ShouldBe("registered");
    }
}
