using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Shared.Options;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed class OptionBindingInitialization
{
    private const string InitializerAttribute = WolverineConventions.GenerationNamespace + ".OptionBindingInitializerAttribute";
    private const string RegisterMethod = OptionBindingNames.QualifiedRegistry + ".Register";
    private const string BindingsType = "GeneratedWolverineOptionBindings";
    private const string BindingsAttribute = BindingsType + "Attribute";

    private readonly StringBuilder metadata = new();
    private readonly StringBuilder methods = new();
    private readonly StringBuilder source = new($$"""
        #nullable disable
        #pragma warning disable CA2255, CS0618

        {{GeneratedSource.Attribute}}
        [global::System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
        file sealed class {{BindingsAttribute}}(global::System.Type optionType)
            : global::{{InitializerAttribute}}(optionType)
        {
            public override void RegisterBindings() => {{BindingsType}}.Initialize();
        }

        {{GeneratedSource.Attribute}}
        [global::System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
        file static class {{BindingsType}}
        {
            [global::System.Runtime.CompilerServices.ModuleInitializer]
            internal static void Initialize()
            {

        """);

    internal void Add(INamedTypeSymbol type, string method, string bindingSource, bool declaredHere)
    {
        source.Append("        ").Append(RegisterMethod).Append('<')
            .Append(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
            .Append(">(static section => ").Append(method)
            .Append("(section, default), typeof(").Append(BindingsType).Append(").Assembly);\n");
        methods.Append(bindingSource);
        metadata.Append("[assembly: ").Append(BindingsAttribute).Append("(typeof(")
            .Append(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).Append("))]\n");
        if (declaredHere)
        {
            metadata.Append(OptionBindingNames.AssemblyMetadataPrefix)
                .Append(SymbolDisplay.FormatLiteral(OptionBindingMetadata.GeneratedBinderKey, true)).Append(", ")
                .Append(SymbolDisplay.FormatLiteral(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), true)).Append(")]\n");
        }
    }

    internal void AddTemplates(GenericOptionTemplates templates, CancellationToken token)
        => templates.AppendExports(metadata, token);

    internal string Build()
    {
        source.Append("    }\n").Append($$"""
                private static bool IsNullValue(global::Microsoft.Extensions.Configuration.IConfigurationSection section)
                    => global::System.String.IsNullOrEmpty(section.Value) &&
                        (section is global::Microsoft.Extensions.Configuration.ConfigurationSection concrete
                            ? concrete.TryGetValue(null, out _)
                            : section.Value is not null);

                private sealed class UnsupportedRuntimeTypeException(global::System.Type type, global::System.Type declaredType, string path)
                    : global::System.NotSupportedException($"Runtime configuration type '{type}' at '{path}' differs from the declared model type '{declaredType}'. Declare the concrete configuration model type.") { }

                private static object ConvertValue<T>(global::Microsoft.Extensions.Configuration.IConfigurationSection section, global::System.ComponentModel.TypeConverter converter)
                {
                    object result = null;
                    {{OptionBindingNames.ParseMethod}}<T>(section, value =>
                    {
                        result = converter.ConvertFromInvariantString(value);
                        return default;
                    });
                    return result;
                }

                private static T CastAssignedValue<T>(object value, global::System.Type targetType)
                {
                    try
                    {
                        return (T)value;
                    }
                    catch (global::System.InvalidCastException)
                    {
                        throw new global::System.ArgumentException($"Object of type '{value.GetType()}' cannot be converted to type '{targetType}'.");
                    }
                }

                private static T[] MergeConstructorSeed<T>(string seed, global::System.Collections.Generic.IEnumerable<T> values)
                {
                    var items = new global::System.Collections.Generic.List<object>();
                    foreach (var character in seed) items.Add(character);
                    foreach (var value in values) items.Add(value);
                    return CopyToArray<T>(items);
                }

                private static T[] CopyToArray<T>(global::System.Collections.Generic.List<object> items)
                {
                    var merged = new T[items.Count];
                    ((global::System.Collections.IList)items).CopyTo(merged, 0);
                    return merged;
                }

            """).Append(methods).Append("}\n");
        return metadata.Append(source).ToString();
    }
}
