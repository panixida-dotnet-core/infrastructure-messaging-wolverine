using Microsoft.CodeAnalysis;

using TypeSubstitutions = System.Collections.Generic.Dictionary<Microsoft.CodeAnalysis.ITypeParameterSymbol, Microsoft.CodeAnalysis.ITypeSymbol>;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.SourceGenerators.Options;

internal sealed partial class OptionTypeDiscovery
{
    private sealed class RecursionGuard
    {
        private readonly Dictionary<ISymbol, ActiveVisit> active = new(SymbolEqualityComparer.Default);

        internal bool TryEnter(ISymbol definition, TypeSubstitutions substitutions, out bool entered)
        {
            if (!active.TryGetValue(definition, out var previous))
            {
                entered = true;
                active.Add(definition, new ActiveVisit(substitutions));
                return true;
            }

            entered = false;
            var arguments = previous.Substitutions.Where(pair => substitutions.ContainsKey(pair.Key)).ToArray();
            var initialRemaining = GenericTypeBudget.MaxRecursiveTypeNodes;
            foreach (var pair in arguments)
            {
                GenericTypeBudget.TryConsume(pair.Value, ref initialRemaining);
            }
            var initialSize = GenericTypeBudget.MaxRecursiveTypeNodes - initialRemaining;
            var allowedSize = Math.Min(GenericTypeBudget.MaxRecursiveTypeNodes, initialSize + previous.RemainingGrowth);
            var budget = allowedSize;
            if (!arguments.All(pair => GenericTypeBudget.TryConsume(substitutions[pair.Key], ref budget)))
            {
                return false;
            }

            previous.RemainingGrowth -= Math.Max(0, allowedSize - budget - initialSize);
            return true;
        }

        internal void Exit(ISymbol definition, bool entered)
        {
            if (entered)
            {
                active.Remove(definition);
            }
        }

        private sealed class ActiveVisit(TypeSubstitutions substitutions)
        {
            internal TypeSubstitutions Substitutions { get; } = substitutions;
            internal int RemainingGrowth { get; set; } = GenericTypeBudget.MaxRecursiveTypeNodes;
        }
    }
}
