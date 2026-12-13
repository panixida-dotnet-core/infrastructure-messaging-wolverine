using Dekaf.Consumer;

using Microsoft.Extensions.Configuration;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options;

internal static class KafkaConsumerOptionValidator
{
    internal static void Validate(KafkaConsumerOption option, IConfigurationSection section)
    {
        if (option.AutoOffsetReset is { } policy)
        {
            if (!Enum.IsDefined(policy))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(option),
                    policy,
                    $"Unknown Kafka {nameof(option.AutoOffsetReset)} value.");
            }

            var configured = section[nameof(option.AutoOffsetReset)];
            if (!string.IsNullOrEmpty(configured) &&
                !string.Equals(configured.Trim(), policy.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Set '{section.Path}:{nameof(option.AutoOffsetReset)}' to a single policy name. Numeric values changed in version 7.");
            }
        }

        if (option.AutoOffsetReset == AutoOffsetReset.ByDuration)
        {
            if (option.AutoOffsetResetDuration is not { } duration || duration < TimeSpan.Zero ||
                duration > DateTimeOffset.UtcNow - DateTimeOffset.UnixEpoch)
            {
                throw new ArgumentException(
                    $"{nameof(AutoOffsetReset.ByDuration)} requires a non-negative {nameof(option.AutoOffsetResetDuration)} that starts at or after the Unix epoch.",
                    nameof(option));
            }
        }
        else if (option.AutoOffsetResetDuration.HasValue)
        {
            throw new ArgumentException(
                $"{nameof(option.AutoOffsetResetDuration)} requires {nameof(option.AutoOffsetReset)} to be {nameof(AutoOffsetReset.ByDuration)}.",
                nameof(option));
        }
    }
}
