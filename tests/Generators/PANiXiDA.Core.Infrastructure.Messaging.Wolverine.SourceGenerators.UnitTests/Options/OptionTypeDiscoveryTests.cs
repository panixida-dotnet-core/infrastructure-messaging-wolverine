using Microsoft.CodeAnalysis.CSharp;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

using static PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options.OptionBindingGeneratorTests;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.UnitTests.Options;

public sealed partial class OptionTypeDiscoveryTests
{
    [Theory(DisplayName = "Option generator discovers closed options through source generic helpers")]
    [InlineData("Register<int>(kafka);", "static void Register<T>(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>();", "int")]
    [InlineData("Register<dynamic>(kafka);", "static void Register<T>(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>();", "dynamic")]
    [InlineData("Register(kafka, 42);", "static void Register<T>(Kafka kafka, T value) => kafka.AddKafkaBroker<Settings<T>>();", "int")]
    [InlineData("Register<int>(kafka);", "static void Register<T>(Kafka kafka) => Other<T[]>(kafka); static void Other<U>(Kafka kafka) => kafka.AddKafkaBroker<Settings<U>>();", "int[]")]
    [InlineData("Registration<int>.Register(kafka);", "static class Registration<T> { public static void Register(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("_ = Create<int>();", "static Settings<T> Create<T>() => new();", "int")]
    [InlineData("Register<int>(kafka);", "static void Register<T>(Kafka kafka) { kafka.AddKafkaBroker<Settings<T>>(); Register<T>(kafka); }", "int")]
    [InlineData("kafka.Register<int>();", "public static void Register<T>(this Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>();", "int")]
    [InlineData("42.Register(kafka);", "public static void Register<T>(this T value, Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>();", "int")]
    [InlineData("Register<int>(kafka);", "static void Register<T>(Kafka kafka) { void Inner() => kafka.AddKafkaBroker<Settings<T>>(); Inner(); }", "int")]
    [InlineData("_ = new Registration<int>(kafka);", "sealed class Registration<T> { public Registration(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Registration<int> registration = new(kafka);", "sealed class Registration<T> { public Registration(Kafka kafka) : this(kafka, 0) {} private Registration(Kafka kafka, int _) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("_ = new Registration<int>(kafka);", "sealed class Registration<T>(Kafka kafka) : RegistrationBase<T>(kafka); class RegistrationBase<T> { protected RegistrationBase(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Registration<int>.Configure(kafka);", "static class Registration<T> { public static System.Action<Kafka> Configure => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Registration<int>.Configure(kafka);", "static class Registration<T> { public static System.Action<Kafka> Configure { get; } = kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Registration<int>.Configure(kafka);", "static class Registration<T> { public static readonly System.Action<Kafka> Configure = kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Registration<int>? registration = new(); registration?.Configure(kafka);", "sealed class Registration<T> { public System.Action<Kafka> Configure => Forward; private System.Action<Kafka> Forward => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Registration<int>.Configure(kafka);", "static class Registration<T> { public static readonly System.Action<Kafka> Configure; static Registration() => Configure = kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Registration<int>.Configure();", "static class Registration<T> { static Registration() => Register(null!); public static void Configure() {} private static void Register(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("_ = new Registration<int>();", "sealed class Registration<T> { static Registration() => Register(null!); private static void Register(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("_ = new Registration<int>();", "sealed class Registration<T> { public readonly Kafka Configuration = Register(null!); private static Kafka Register(Kafka kafka) { kafka.AddKafkaBroker<Settings<T>>(); return kafka; } }", "int")]
    [InlineData("_ = new Registration<int>();", "sealed class Registration<T> { public Kafka Configuration { get; } = Register(null!); private static Kafka Register(Kafka kafka) { kafka.AddKafkaBroker<Settings<T>>(); return kafka; } }", "int")]
    [InlineData("Registration<int>.Configure();", "static class Registration<T> { private static readonly Kafka Configuration = Register(null!); public static void Configure() {} private static Kafka Register(Kafka kafka) { kafka.AddKafkaBroker<Settings<T>>(); return kafka; } }", "int")]
    [InlineData("Registration<int>.Configure();", "static class Registration<T> { public static Kafka Configuration { get; } = Register(null!); public static void Configure() {} private static Kafka Register(Kafka kafka) { kafka.AddKafkaBroker<Settings<T>>(); return kafka; } }", "int")]
    [InlineData("_ = new Registration<int>();", "sealed class Registration<T> : RegistrationBase<T>; class RegistrationBase<T> { protected RegistrationBase() => Register(null!); private static void Register(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("_ = new Registration<int>();", "sealed class Registration<T> : RegistrationBase<T> { public Registration() {} } class RegistrationBase<T> { protected RegistrationBase() => Register(null!); private static void Register(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("_ = new Registration();", "sealed class Registration : RegistrationBase<int>; class RegistrationBase<T> { private RegistrationBase() {} protected RegistrationBase(string required) {} protected RegistrationBase(params long[] values) {} protected RegistrationBase(int value = 42) => Register(null!); private static void Register(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("_ = new Registration<int>();", "sealed class Registration<T> : RegistrationBase<T>; class RegistrationBase<T> { protected RegistrationBase(params int[] values) => Register(null!); private static void Register(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("_ = new Registration<int>(kafka);", "sealed class Registration<T> : RegistrationBase<T> { public Registration(Kafka kafka) : base(kafka) {} } class RegistrationBase<T> { protected RegistrationBase(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("IRegistration registration = new Registration<int>(); registration.Configure(kafka);", "interface IRegistration { void Configure(Kafka kafka); } sealed class Registration<T> : IRegistration { public void Configure(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Configure(new Registration<int>(), kafka);", "static void Configure(IRegistration registration, Kafka kafka) => registration.Configure(kafka); interface IRegistration { void Configure(Kafka kafka); } sealed class Registration<T> : IRegistration { void IRegistration.Configure(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Configure<int, byte>(kafka);", "static void Configure<T, U>(Kafka kafka) { IRegistration<T> registration = new Registration<T>(); registration.Configure<U>(kafka); } interface IRegistration<S> { void Configure<U>(Kafka kafka); } sealed class Registration<T> : IRegistration<T> { void IRegistration<T>.Configure<U>(Kafka kafka) => kafka.AddKafkaBroker<Settings<U>>(); }", "byte")]
    [InlineData("IRegistration registration = new Registration(); registration.Configure(kafka);", "interface IRegistration { void Configure(Kafka kafka); } class RegistrationBase<T> : IRegistration { void IRegistration.Configure(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); } sealed class Registration : RegistrationBase<int>;", "int")]
    [InlineData("IRegistration<int> registration = new Registration<int>(); registration.Configure(kafka);", "interface IRegistration<T> { void Configure(Kafka kafka) => Register(kafka); static void Register(Kafka kafka) { Local(); void Local() => kafka.AddKafkaBroker<Settings<T>>(); } } sealed class Registration<T> : IRegistration<T>;", "int")]
    [InlineData("IRegistration registration = new Registration<int>(); registration.Configure(kafka);", "interface IRegistration { void Configure(Kafka kafka); } sealed class Registration<T> : IRegistration { public void Configure(Kafka kafka) { kafka.AddKafkaBroker<Settings<T>>(); IRegistration next = new Registration<T[]>(); next.Configure(kafka); } }", "int")]
    [InlineData("BaseRegistration registration = new Registration<int>(); registration.Configure(kafka); _ = new OtherRegistration();", "class BaseRegistration { public virtual void Configure(Kafka kafka) {} } class MiddleRegistration : BaseRegistration { public override void Configure(Kafka kafka) {} } sealed class Registration<T> : MiddleRegistration { public override void Configure(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); } sealed class OtherRegistration : BaseRegistration;", "int")]
    [InlineData("Configure(new Registration(), kafka);", "static void Configure(BaseRegistration<int> registration, Kafka kafka) => registration.Configure(kafka); abstract class BaseRegistration<T> { public abstract void Configure(Kafka kafka); } class MiddleRegistration<T> : BaseRegistration<T> { public override void Configure(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); } sealed class Registration : MiddleRegistration<int> { public new void Configure(Kafka kafka) {} }", "int")]
    [InlineData("Register<byte>(kafka);", "static void Register<T>(Kafka kafka) { MiddleRegistration registration = new Registration<int>(); registration.Configure<T>(kafka); } abstract class BaseRegistration { public abstract void Configure<T>(Kafka kafka); } class MiddleRegistration : BaseRegistration { public override void Configure<T>(Kafka kafka) {} } sealed class Registration<U> : MiddleRegistration { public override void Configure<T>(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "byte")]
    [InlineData("IRegistration<object> registration = new Registration<string>(); registration.Configure(kafka); _ = new Registration<int>();", "interface IRegistration<out T> { void Configure(Kafka kafka); } interface IOther; sealed class Registration<T> : IRegistration<T>, IOther { public void Configure(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "string")]
    [InlineData("IRegistration registration = new Registration<int>(); registration.Configure(kafka);", "interface IRegistration { System.Action<Kafka> Configure { get; } } sealed class Registration<T> : IRegistration { public System.Action<Kafka> Configure => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("IRegistration registration = new Registration<int>(); registration.Configure(kafka);", "interface IRegistration { System.Action<Kafka> Configure { get; } } sealed class Registration<T> : IRegistration { System.Action<Kafka> IRegistration.Configure { get => kafka => kafka.AddKafkaBroker<Settings<T>>(); } }", "int")]
    [InlineData("BaseRegistration registration = new Registration<int>(); registration.Configure(kafka);", "abstract class BaseRegistration { public abstract System.Action<Kafka> Configure { get; } } sealed class Registration<T> : BaseRegistration { public override System.Action<Kafka> Configure => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("IRegistration registration = new Registration<int>(); registration.Kafka = kafka;", "interface IRegistration { Kafka Kafka { set; } } sealed class Registration<T> : IRegistration { public Kafka Kafka { set => value.AddKafkaBroker<Settings<T>>(); } }", "int")]
    [InlineData("IRegistration registration = new Registration<int>(); _ = registration[kafka];", "interface IRegistration { int this[Kafka kafka] { get; } } sealed class Registration<T> : IRegistration { public int this[Kafka kafka] { get { kafka.AddKafkaBroker<Settings<T>>(); return 0; } } }", "int")]
    [InlineData("Registration<int>.Configure(kafka);", "static partial class Registration<T> { public static partial void Configure(Kafka kafka); } static partial class Registration<T> { public static partial void Configure(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Registration.Configure<int>(kafka);", "static partial class Registration { public static partial void Configure<T>(Kafka kafka); } static partial class Registration { public static partial void Configure<T>(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Registration<int>.Configure(kafka);", "static partial class Registration<T> { public static partial System.Action<Kafka> Configure { get; } } static partial class Registration<T> { public static partial System.Action<Kafka> Configure => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("_ = new Registration<int>(kafka);", "sealed partial class Registration<T> { public partial Registration(Kafka kafka); } sealed partial class Registration<T> { public partial Registration(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Registration<int>.Configure += _ => {};", "static partial class Registration<T> { public static partial event System.Action<Kafka> Configure; } static partial class Registration<T> { public static partial event System.Action<Kafka> Configure { add => ((Kafka)null!).AddKafkaBroker<Settings<T>>(); remove {} } }", "int")]
    [InlineData("IRegistration registration = new Registration<int>(); registration.Configure += _ => {};", "interface IRegistration { event System.Action<Kafka> Configure; } sealed class Registration<T> : IRegistration { public event System.Action<Kafka> Configure { add => ((Kafka)null!).AddKafkaBroker<Settings<T>>(); remove {} } }", "int")]
    [InlineData("Register<int, string>(kafka, false);", "static void Register<TFirst, TSecond>(Kafka kafka, bool swapped) { kafka.AddKafkaBroker<Settings<TFirst>>(); if (!swapped) Register<TSecond, TFirst>(kafka, true); }", "string")]
    [InlineData("Register<int>(kafka, false);", "static void Register<T>(Kafka kafka, bool swapped) { kafka.AddKafkaBroker<Settings<T>>(); if (!swapped) Other<T>(kafka); } static void Other<U>(Kafka kafka) => Register<string>(kafka, true);", "string")]
    [InlineData("IRegistration registration = new Registration<int, string>(); registration.Configure(kafka, false);", "interface IRegistration { void Configure(Kafka kafka, bool swapped); } sealed class Registration<TFirst, TSecond> : IRegistration { public void Configure(Kafka kafka, bool swapped) { kafka.AddKafkaBroker<Settings<TFirst>>(); if (!swapped) { IRegistration next = new Registration<TSecond, TFirst>(); next.Configure(kafka, true); } } }", "string")]
    [InlineData("Register<int>(kafka, false);", "static void Register<T>(Kafka kafka, bool wrapped) { kafka.AddKafkaBroker<Settings<T>>(); if (!wrapped) Register<System.Collections.Generic.List<T>>(kafka, true); }", "global::System.Collections.Generic.List<int>")]
    [InlineData("System.Action<Kafka> configure = new Registration<int>(); configure(kafka);", "sealed class Registration<T> { public static implicit operator System.Action<Kafka>(Registration<T> _) => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Run(new Registration<int>(), kafka);", "static void Run(System.Action<Kafka> configure, Kafka kafka) => configure(kafka); sealed class Registration<T> { public static implicit operator System.Action<Kafka>(Registration<T> _) => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("var configure = (System.Action<Kafka>)new Registration<int>(); configure(kafka);", "sealed class Registration<T> { public static explicit operator System.Action<Kafka>(Registration<T> _) => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("Create<int>()(kafka);", "static System.Action<Kafka> Create<T>() => new Registration<T>(); sealed class Registration<T> { public static implicit operator System.Action<Kafka>(Registration<T> _) => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("var configure = +new Registration<int>(); configure(kafka);", "sealed class Registration<T> { public static System.Action<Kafka> operator +(Registration<T> _) => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("var configure = new Registration<int>() + kafka; configure(kafka);", "sealed class Registration<T> { public static System.Action<Kafka> operator +(Registration<T> _, Kafka kafka) => target => target.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("var registration = new Registration<int>(kafka); registration++;", "sealed class Registration<T>(Kafka kafka) { public static Registration<T> operator ++(Registration<T> value) { value.Configure(); return value; } private void Configure() => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("var registration = new Registration<int>(); registration += kafka;", "sealed class Registration<T> { public static Registration<T> operator +(Registration<T> value, Kafka kafka) { kafka.AddKafkaBroker<Settings<T>>(); return value; } }", "int")]
    [InlineData("Run(new Registration<int>(), kafka);", "static void Run<T>(T registration, Kafka kafka) where T : IRegistration<T> => (+registration)(kafka); interface IRegistration<T> where T : IRegistration<T> { static abstract System.Action<Kafka> operator +(T registration); } sealed class Registration<T> : IRegistration<Registration<T>> { public static System.Action<Kafka> operator +(Registration<T> _) => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("_ = new Registration<int> { kafka };", "sealed class Registration<T> : System.Collections.IEnumerable { public void Add(Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>(); public System.Collections.IEnumerator GetEnumerator() => throw new System.NotSupportedException(); }", "int")]
    [InlineData("_ = new Registration<int> { { kafka, 1 } };", "sealed class Registration<T> : System.Collections.IEnumerable { public void Add(Kafka kafka, int _) => kafka.AddKafkaBroker<Settings<T>>(); public System.Collections.IEnumerator GetEnumerator() => throw new System.NotSupportedException(); }", "int")]
    [InlineData("_ = new Registration<int> { kafka };", "public sealed class Registration<T> : System.Collections.IEnumerable { public System.Collections.IEnumerator GetEnumerator() => throw new System.NotSupportedException(); } public static void Add<T>(this Registration<T> registration, Kafka kafka) => kafka.AddKafkaBroker<Settings<T>>();", "int")]
    [InlineData("foreach (var configure in new Registration<int>()) configure(kafka);", "sealed class Registration<T> { public System.Collections.Generic.IEnumerator<System.Action<Kafka>> GetEnumerator() { yield return kafka => kafka.AddKafkaBroker<Settings<T>>(); } }", "int")]
    [InlineData("System.Collections.Generic.IEnumerable<System.Action<Kafka>> registration = new Registration<int>(); foreach (var configure in registration) configure(kafka);", "sealed class Registration<T> : System.Collections.Generic.IEnumerable<System.Action<Kafka>> { System.Collections.Generic.IEnumerator<System.Action<Kafka>> System.Collections.Generic.IEnumerable<System.Action<Kafka>>.GetEnumerator() { yield return kafka => kafka.AddKafkaBroker<Settings<T>>(); } System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => throw new System.NotSupportedException(); }", "int")]
    [InlineData("foreach (var configure in new Registration<int>()) configure(kafka);", "sealed class Registration<T> { public Enumerator GetEnumerator() => new(); public sealed class Enumerator { public bool MoveNext() => false; public System.Action<Kafka> Current => kafka => kafka.AddKafkaBroker<Settings<T>>(); } }", "int")]
    [InlineData("foreach (System.Action<Kafka> configure in new[] { new Registration<int>() }) configure(kafka);", "sealed class Registration<T> { public static implicit operator System.Action<Kafka>(Registration<T> _) => kafka => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("_ = Run<int>(kafka);", "static async System.Threading.Tasks.Task Run<T>(Kafka kafka) { var configure = await new Registration<T>(); configure(kafka); } static async System.Threading.Tasks.Task Ignore(dynamic source) { foreach (var _ in source) {} await source; } sealed class Registration<T> { public Awaiter GetAwaiter() => new(); public sealed class Awaiter : System.Runtime.CompilerServices.INotifyCompletion { public bool IsCompleted => true; public void OnCompleted(System.Action continuation) => continuation(); public System.Action<Kafka> GetResult() => kafka => kafka.AddKafkaBroker<Settings<T>>(); } }", "int")]
    [InlineData("using (new Registration<int>(kafka)) { _ = new System.Collections.Generic.List<int> { 1 }; }", "sealed class Registration<T> : System.IDisposable { private readonly Kafka kafka; public Registration(Kafka kafka) => this.kafka = kafka; public void Dispose() => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("using System.IDisposable registration = new Registration<int>(kafka);", "sealed class Registration<T> : System.IDisposable { private readonly Kafka kafka; public Registration(Kafka kafka) => this.kafka = kafka; void System.IDisposable.Dispose() => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("using var registration = new Registration<int>(kafka);", "ref struct Registration<T> { private readonly Kafka kafka; public Registration(Kafka kafka) => this.kafka = kafka; public void Dispose() => kafka.AddKafkaBroker<Settings<T>>(); }", "int")]
    [InlineData("_ = Run<int>(kafka);", "static async System.Threading.Tasks.Task Run<T>(Kafka kafka) { await using var registration = new Registration<T>(kafka); } sealed class Registration<T> { private readonly Kafka kafka; public Registration(Kafka kafka) => this.kafka = kafka; public System.Threading.Tasks.ValueTask DisposeAsync(int optional = 0) { kafka.AddKafkaBroker<Settings<T>>(); return default; } }", "int")]
    [InlineData("var (configure, _) = new Registration<int>(); configure(kafka);", "sealed class Registration<T> { public void Deconstruct(out System.Action<Kafka> configure, out int id) { configure = kafka => kafka.AddKafkaBroker<Settings<T>>(); id = 0; } }", "int")]
    [InlineData("System.Action<Kafka> configure; (configure, _) = new Registration<int>(); configure(kafka);", "public sealed class Registration<T>; public static void Deconstruct<T>(this Registration<T> registration, out System.Action<Kafka> configure, out int id) { configure = kafka => kafka.AddKafkaBroker<Settings<T>>(); id = 0; }", "int")]
    [InlineData("var ((configure, _), _) = new Group<int>(); configure(kafka);", "sealed class Group<T> { public void Deconstruct(out Registration<T> registration, out int id) { registration = new(); id = 0; } } sealed class Registration<T> { public void Deconstruct(out System.Action<Kafka> configure, out int id) { configure = kafka => kafka.AddKafkaBroker<Settings<T>>(); id = 0; } }", "int")]
    [InlineData("foreach (var (configure, _) in new[] { new Registration<int>() }) configure(kafka);", "sealed class Registration<T> { public void Deconstruct(out System.Action<Kafka> configure, out int id) { configure = kafka => kafka.AddKafkaBroker<Settings<T>>(); id = 0; } }", "int")]
    [InlineData("if (new Registration<int>() is (var configure, _)) configure(kafka);", "sealed class Registration<T> { public void Deconstruct(out System.Action<Kafka> configure, out int id) { configure = kafka => kafka.AddKafkaBroker<Settings<T>>(); id = 0; } }", "int")]
    public void GeneratorShouldDiscoverGenericHelpers(string call, string helper, string argument)
        => AssertDiscoversGenericHelper(call, helper, argument);

    [Theory(DisplayName = "Option generator discovers closed options from unqualified property and field references")]
    [InlineData("using static Registration<int>;", "", "public static System.Action<Kafka> ConfigureBroker => kafka => kafka.AddKafkaBroker<Settings<T>>();")]
    [InlineData("using static Registration<int>;", "", "public static readonly System.Action<Kafka> ConfigureBroker = kafka => kafka.AddKafkaBroker<Settings<T>>();")]
    [InlineData("", ": Registration<int>", "protected static System.Action<Kafka> ConfigureBroker => kafka => kafka.AddKafkaBroker<Settings<T>>();")]
    public void GeneratorShouldDiscoverUnqualifiedGenericMember(string import, string inheritance, string member)
    {
        var compilation = CreateCompilation($$"""
            using Kafka = PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations.WolverineKafkaConfiguration;
            {{import}}
            public sealed class Settings<T> : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            public class Registration<T> { {{member}} }
            public sealed class Host {{inheritance}}
            {
                public static void Register(Kafka kafka)
                {
                    var configure = ConfigureBroker;
                    configure(kafka);
                }
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::Settings<int>>");
    }

    private static void AssertDiscoversGenericHelper(string call, string helper, string argument, bool allowUnsafe = false, string additionalSource = "", string imports = "")
    {
        var compilation = CreateCompilation($$"""
            {{imports}}
            using Kafka = PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations.WolverineKafkaConfiguration;
            public sealed class Settings<T> : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            public static class Setup
            {
                public static void Configure(Kafka kafka) { {{call}} }
                {{helper}}
            }
            {{additionalSource}}
            """);

        compilation = compilation.WithOptions(compilation.Options.WithAllowUnsafe(allowUnsafe));
        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::Settings<" + argument + ">>");
    }

    [Fact(DisplayName = "Option generator still registers options when calls and enumeration are incomplete")]
    public void GeneratorShouldContinueAfterUnboundCallsAndEnumeration()
    {
        var compilation = CreateCompilation("""
            public sealed class Settings : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            public sealed class ValuesAttribute(int[] values) : System.Attribute;
            [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(BrokenBuilder<,>))]
            public struct BrokenTask<T>;
            public struct BrokenBuilder<T, U>;
            public struct SingleBuilder<T>;
            public static class BrokenAsync
            {
                public static async BrokenTask<int> WrongArity() { await System.Threading.Tasks.Task.Yield(); return default; }
                [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(SingleBuilder<>))]
                public static async T WrongReturn<T>() { await System.Threading.Tasks.Task.Yield(); return default!; }
            }
            [Values([..new[] { 1 }])]
            public static class Setup
            {
                public static void Configure()
                {
                    unsafe { fixed (int* pointer) { } }
                    Missing();
                    _ = new Missing();
                    System.Linq.Enumerable.First<int>(unknown: 1);
                    foreach (var item in new object()) { }
                    var untyped = [..new[] { 1 }];
                }
            }
            """);

        var driver = CSharpGeneratorDriver.Create(new OptionBindingGenerator()).RunGenerators(compilation, TestContext.Current.CancellationToken);
        var result = driver.GetRunResult();

        result.Diagnostics.ShouldBeEmpty();
        result.GeneratedTrees.ShouldContain(tree => tree.ToString().Contains(".Register<global::Settings>", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "Option generator substitutes nested containing types in generic helpers")]
    public void GeneratorShouldDiscoverNestedGenericHelpers()
    {
        var compilation = CreateCompilation("""
            using Kafka = PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations.WolverineKafkaConfiguration;
            public class Outer<T>
            {
                public sealed class Settings<U> : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
                public sealed class Nested : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            }
            public static class Setup
            {
                public static void Configure(Kafka kafka) { Register<int>(kafka); Register<string>(kafka); }
                static void Register<T>(Kafka kafka)
                {
                    kafka.AddKafkaBroker<Outer<T>.Settings<T[]>>();
                    kafka.AddKafkaBroker<Outer<T>.Nested>();
                    _ = typeof(Outer<>);
                }
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldContain(".Register<global::Outer<int>.Settings<int[]>>");
        source.ShouldContain(".Register<global::Outer<string>.Settings<string[]>>");
        source.ShouldContain(".Register<global::Outer<int>.Nested>");
        source.ShouldContain(".Register<global::Outer<string>.Nested>");
    }

    [Fact(DisplayName = "Option generator does not emit open array arguments from uncalled generic helpers")]
    public void GeneratorShouldSkipOpenArrayArguments()
    {
        var compilation = CreateCompilation("""
            public sealed class Settings<T> : PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options.KafkaBrokerOption;
            public static class Setup
            {
                public static void Register<T>(PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations.WolverineKafkaConfiguration kafka)
                    => kafka.AddKafkaBroker<Settings<T[]>>();
            }
            """);

        var (source, diagnostics) = Generate(compilation);

        diagnostics.ShouldBeEmpty();
        source.ShouldNotContain(".Register<global::Settings<");
    }
}
