using Confluent.Kafka;

using Dekaf.Producer;

using Microsoft.Extensions.Configuration;

using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Generation;
using PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Options;

using Wolverine;
using Wolverine.Kafka;

using DekafOffsetReset = Dekaf.Consumer.AutoOffsetReset;

namespace PANiXiDA.Core.Infrastructure.Messaging.Wolverine.Configurations;

/// <summary>
/// Builds Wolverine Kafka broker, producer, and consumer topology from configuration sections.
/// </summary>
public sealed class WolverineKafkaConfiguration
{
    private readonly WolverineOptions wolverineOptions;
    private readonly IConfiguration configuration;

    internal WolverineKafkaConfiguration(
        WolverineOptions wolverineOptions,
        IConfiguration configuration)
    {
        this.wolverineOptions = wolverineOptions;
        this.configuration = configuration;
    }

    /// <summary>
    /// Registers a durable Kafka producer from the child section named after the event type.
    /// </summary>
    /// <typeparam name="TEvent">The domain event type to publish.</typeparam>
    /// <param name="parentSectionName">The parent configuration section. Defaults to Messaging:Producers.</param>
    /// <returns>The Wolverine Kafka sender configuration for additional topic tuning.</returns>
    public KafkaSubscriberConfiguration AddProducer<TEvent>(string parentSectionName = "Messaging:Producers")
        where TEvent : DomainEvent
    {
        var option = GetRequiredOption<KafkaProducerOption>($"{parentSectionName}:{typeof(TEvent).Name}");
        return RegisterKafkaProducer<TEvent>(option);
    }

    /// <summary>
    /// Registers a durable Kafka consumer from the child section named after the event type.
    /// </summary>
    /// <typeparam name="TEvent">The domain event type consumed from the topic.</typeparam>
    /// <param name="parentSectionName">The parent configuration section. Defaults to Messaging:Consumers.</param>
    /// <returns>The Wolverine Kafka listener configuration for additional topic tuning.</returns>
    public KafkaListenerConfiguration AddConsumer<TEvent>(string parentSectionName = "Messaging:Consumers")
        where TEvent : DomainEvent
    {
        var option = GetRequiredOption<KafkaConsumerOption>($"{parentSectionName}:{typeof(TEvent).Name}");
        return RegisterKafkaConsumer<TEvent>(option);
    }

    /// <summary>
    /// Registers a Kafka broker from the specified configuration section.
    /// </summary>
    /// <param name="sectionName">The broker configuration section. Defaults to Messaging:Kafka.</param>
    /// <returns>The Wolverine Kafka transport expression for additional configuration.</returns>
    public KafkaTransportExpression AddKafkaBroker(string sectionName = "Messaging:Kafka")
    {
        return RegisterKafkaBroker(GetRequiredOption<KafkaBrokerOption>(sectionName));
    }

    /// <summary>
    /// Registers a Kafka broker from the section named after <typeparamref name="TOption"/>.
    /// </summary>
    /// <typeparam name="TOption">The configuration model type inherited from <see cref="KafkaBrokerOption"/>.</typeparam>
    /// <returns>The Wolverine Kafka transport expression for additional configuration.</returns>
    public KafkaTransportExpression AddKafkaBroker<TOption>()
        where TOption : KafkaBrokerOption, new()
    {
        var option = GetRequiredOption<TOption>();

        return RegisterKafkaBroker(option);
    }

    /// <summary>
    /// Registers a Kafka producer for an event type from the section named after <typeparamref name="TOption"/>.
    /// </summary>
    /// <typeparam name="TOption">The configuration model type inherited from <see cref="KafkaProducerOption"/>.</typeparam>
    /// <typeparam name="TEvent">The domain event type to publish.</typeparam>
    /// <returns>The Wolverine Kafka sender configuration for additional topic tuning.</returns>
    public KafkaSubscriberConfiguration AddKafkaProducer<TOption, TEvent>()
        where TOption : KafkaProducerOption, new()
        where TEvent : DomainEvent
    {
        var option = GetRequiredOption<TOption>();

        return RegisterKafkaProducer<TEvent>(option);
    }

    /// <summary>
    /// Registers a Kafka consumer for an event type from the section named after <typeparamref name="TOption"/>.
    /// </summary>
    /// <typeparam name="TOption">The configuration model type inherited from <see cref="KafkaConsumerOption"/>.</typeparam>
    /// <typeparam name="TEvent">The domain event type consumed from the topic.</typeparam>
    /// <returns>The Wolverine Kafka listener configuration for additional topic tuning.</returns>
    public KafkaListenerConfiguration AddKafkaConsumer<TOption, TEvent>()
        where TOption : KafkaConsumerOption, new()
        where TEvent : DomainEvent
    {
        var option = GetRequiredOption<TOption>();

        return RegisterKafkaConsumer<TEvent>(option);
    }

    private KafkaTransportExpression RegisterKafkaBroker(KafkaBrokerOption option)
    {
        if (string.IsNullOrWhiteSpace(option.BootstrapServers))
        {
            throw new ArgumentException(
                "The Kafka bootstrap servers value must not be empty.",
                nameof(option));
        }

        var broker = string.IsNullOrWhiteSpace(option.BrokerName)
            ? wolverineOptions.UseKafka(option.BootstrapServers)
            : wolverineOptions.AddNamedKafkaBroker(
                new BrokerName(option.BrokerName),
                option.BootstrapServers);

        return broker.ConfigureProducers(config => config.Partitioner ??= PartitionerType.ConsistentRandom);
    }

    private KafkaSubscriberConfiguration RegisterKafkaProducer<TEvent>(KafkaProducerOption option)
        where TEvent : DomainEvent
    {
        ValidateTopicName(option.TopicName);

        var publisher = wolverineOptions.PublishMessage<TEvent>();
        var subscriber = string.IsNullOrWhiteSpace(option.BrokerName)
            ? publisher.ToKafkaTopic(option.TopicName)
            : publisher.ToKafkaTopicOnNamedBroker(
                new BrokerName(option.BrokerName),
                option.TopicName);

        return subscriber.UseDurableOutbox();
    }

    private KafkaListenerConfiguration RegisterKafkaConsumer<TEvent>(KafkaConsumerOption option)
        where TEvent : DomainEvent
    {
        ValidateTopicName(option.TopicName);

        if (option.GroupProtocol is not (null or GroupProtocol.Consumer))
        {
            throw new NotSupportedException(
                $"Kafka GroupProtocol '{option.GroupProtocol}' is unsupported. Wolverine 7 requires Kafka 4.0 or later with KIP-848. Omit GroupProtocol or specify Consumer.");
        }

        DekafOffsetReset? offsetReset = option.AutoOffsetReset switch
        {
            null => null,
            AutoOffsetReset.Earliest => DekafOffsetReset.Earliest,
            AutoOffsetReset.Latest => DekafOffsetReset.Latest,
            AutoOffsetReset.Error => DekafOffsetReset.None,
            _ => throw new ArgumentOutOfRangeException(
                nameof(option),
                option.AutoOffsetReset,
                $"Unknown Kafka {nameof(option.AutoOffsetReset)} value.")
        };

        var listener = string.IsNullOrWhiteSpace(option.BrokerName)
            ? wolverineOptions.ListenToKafkaTopic(option.TopicName)
            : wolverineOptions.ListenToKafkaTopicOnNamedBroker(
                new BrokerName(option.BrokerName),
                option.TopicName);

        listener.DefaultIncomingMessage<TEvent>();

        if (!string.IsNullOrWhiteSpace(option.ConsumerGroupId) || offsetReset.HasValue)
        {
            listener.ConfigureConsumer(config =>
            {
                if (!string.IsNullOrWhiteSpace(option.ConsumerGroupId))
                {
                    config.GroupId = option.ConsumerGroupId;
                }

                config.AutoOffsetReset = offsetReset;
            });
        }

        return listener.UseDurableInbox();
    }

    private TOption GetRequiredOption<TOption>()
        where TOption : class, new()
    {
        return GetRequiredOption<TOption>(typeof(TOption).Name);
    }

    private TOption GetRequiredOption<TOption>(string sectionName)
        where TOption : class, new()
    {
        return OptionBindingRegistry.GetRequired<TOption>(configuration, sectionName);
    }

    private static void ValidateTopicName(string topicName)
    {
        if (string.IsNullOrWhiteSpace(topicName))
        {
            throw new ArgumentException(
                "The Kafka topic name must not be empty.",
                nameof(topicName));
        }
    }
}
