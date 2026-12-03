using RabbitMQ.Client;

namespace AdTrackerApi.Services;

internal static class RabbitMqTopology
{
    public const string DeadLetterExchange = "ad-events.dead";
    public const string DeadLetterQueue = "ad-events.dead";
    public const string RetryExchange = "ad-events.retry";

    public static async Task DeclareAsync(
        IChannel channel,
        RabbitMqSettings settings,
        CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(
            DeadLetterExchange,
            ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            DeadLetterQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            DeadLetterQueue,
            DeadLetterExchange,
            settings.QueueName,
            cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            RetryExchange,
            ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        var mainQueueArguments = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = DeadLetterExchange,
            ["x-dead-letter-routing-key"] = settings.QueueName
        };
        await channel.QueueDeclareAsync(
            settings.QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: mainQueueArguments,
            cancellationToken: cancellationToken);

        var retryDelays = GetRetryDelays(settings.RetryDelaySeconds);
        for (var index = 0; index < retryDelays.Length; index++)
        {
            var retryNumber = index + 1;
            var routingKey = RetryRoutingKey(retryNumber);
            var retryQueueArguments = new Dictionary<string, object?>
            {
                ["x-message-ttl"] = retryDelays[index],
                ["x-dead-letter-exchange"] = string.Empty,
                ["x-dead-letter-routing-key"] = settings.QueueName
            };
            var queueName = $"{settings.QueueName}.{routingKey}";
            await channel.QueueDeclareAsync(
                queueName,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: retryQueueArguments,
                cancellationToken: cancellationToken);
            await channel.QueueBindAsync(
                queueName,
                RetryExchange,
                routingKey,
                cancellationToken: cancellationToken);
        }
    }

    public static string RetryRoutingKey(int retryNumber) =>
        $"retry.{Math.Clamp(retryNumber, 1, 3)}";

    private static int[] GetRetryDelays(int baseDelaySeconds)
    {
        var safeDelay = Math.Clamp(baseDelaySeconds, 1, 3600);
        return
        [
            safeDelay * 1000,
            (int)Math.Min((long)safeDelay * 6 * 1000, int.MaxValue),
            (int)Math.Min((long)safeDelay * 24 * 1000, int.MaxValue)
        ];
    }
}
