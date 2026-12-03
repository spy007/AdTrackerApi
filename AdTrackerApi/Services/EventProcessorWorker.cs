using System.Globalization;
using System.Text.Json;
using AdTrackerApi.Data;
using AdTrackerApi.DTOs;
using AdTrackerApi.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using Npgsql;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace AdTrackerApi.Services;

public sealed class EventProcessorWorker : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly RabbitMqSettings? _settings;
    private readonly EventQueue? _testQueue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EventProcessorWorker> _logger;

    public EventProcessorWorker(
        IOptions<RabbitMqSettings> settings,
        IServiceScopeFactory scopeFactory,
        ILogger<EventProcessorWorker> logger)
    {
        _settings = settings.Value;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // Retains the in-memory adapter for isolated legacy worker tests.
    public EventProcessorWorker(
        EventQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger<EventProcessorWorker> logger)
    {
        _testQueue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        _testQueue is null
            ? ConsumeFromRabbitMqAsync(stoppingToken)
            : ConsumeFromTestQueueAsync(stoppingToken);

    private async Task ConsumeFromRabbitMqAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeConnectionAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "RabbitMQ connection failed; retrying shortly.");
                try
                {
                    await Task.Delay(
                        TimeSpan.FromSeconds(Math.Clamp(_settings!.RetryDelaySeconds, 1, 60)),
                        stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private async Task ConsumeConnectionAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = _settings!.HostName,
            Port = _settings.Port,
            UserName = _settings.UserName,
            Password = _settings.Password
        };

        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true),
            stoppingToken);
        await RabbitMqTopology.DeclareAsync(channel, _settings, stoppingToken);
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken: stoppingToken);

        var connectionClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var channelClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.ConnectionShutdownAsync += (_, _) =>
        {
            connectionClosed.TrySetResult();
            return Task.CompletedTask;
        };
        channel.ChannelShutdownAsync += (_, _) =>
        {
            channelClosed.TrySetResult();
            return Task.CompletedTask;
        };

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            AdEventDto? adEvent;
            try
            {
                adEvent = JsonSerializer.Deserialize<AdEventDto>(delivery.Body.Span, JsonOptions);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Dead-lettering malformed ad event message.");
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            if (!AdEventRules.IsValid(adEvent, out var validationError))
            {
                _logger.LogWarning(
                    "Dead-lettering invalid ad event: {ValidationError}",
                    validationError);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            try
            {
                await EventDeliveryAcknowledgement.PersistThenAcknowledgeAsync(
                    ct => PersistEventAsync(adEvent!, ct),
                    ct => channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, ct).AsTask(),
                    stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Leave the delivery unacknowledged so RabbitMQ can redeliver it on shutdown.
            }
            catch (Exception exception) when (IsTransientDatabaseFailure(exception))
            {
                await RetryOrDeadLetterAsync(channel, delivery, adEvent!, exception);
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Permanent failure persisting event {EventId}; dead-lettering.",
                    adEvent!.EventId);
                await channel.BasicNackAsync(
                    delivery.DeliveryTag,
                    multiple: false,
                    requeue: false,
                    cancellationToken: CancellationToken.None);
            }
        };

        await channel.BasicConsumeAsync(
            queue: _settings.QueueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation("Consuming ad events from RabbitMQ queue {QueueName}.", _settings.QueueName);
        await Task.WhenAny(
            connectionClosed.Task,
            channelClosed.Task,
            Task.Delay(Timeout.Infinite, stoppingToken));
    }

    private async Task RetryOrDeadLetterAsync(
        IChannel channel,
        BasicDeliverEventArgs delivery,
        AdEventDto adEvent,
        Exception exception)
    {
        var retryCount = ReadRetryCount(delivery.BasicProperties.Headers);
        if (retryCount is null || retryCount >= _settings!.MaxRetryAttempts)
        {
            _logger.LogError(
                exception,
                "Event {EventId} exhausted its retry limit; dead-lettering.",
                adEvent.EventId);
            await channel.BasicNackAsync(
                delivery.DeliveryTag,
                multiple: false,
                requeue: false,
                cancellationToken: CancellationToken.None);
            return;
        }

        var nextAttempt = retryCount.Value + 1;
        var headers = delivery.BasicProperties.Headers is null
            ? new Dictionary<string, object?>()
            : new Dictionary<string, object?>(delivery.BasicProperties.Headers);
        headers["x-retry-count"] = nextAttempt;
        var properties = new BasicProperties
        {
            ContentType = delivery.BasicProperties.ContentType,
            DeliveryMode = DeliveryModes.Persistent,
            Headers = headers
        };

        try
        {
            await channel.BasicPublishAsync(
                exchange: RabbitMqTopology.RetryExchange,
                routingKey: RabbitMqTopology.RetryRoutingKey(nextAttempt),
                mandatory: true,
                basicProperties: properties,
                body: delivery.Body,
                cancellationToken: CancellationToken.None);
            await channel.BasicAckAsync(
                delivery.DeliveryTag,
                multiple: false,
                cancellationToken: CancellationToken.None);
            _logger.LogWarning(
                exception,
                "Scheduled event {EventId} for retry {RetryNumber}.",
                adEvent.EventId,
                nextAttempt);
        }
        catch (Exception publishException)
        {
            _logger.LogError(
                publishException,
                "Could not safely schedule event {EventId} for retry; retaining delivery.",
                adEvent.EventId);
            await channel.BasicNackAsync(
                delivery.DeliveryTag,
                multiple: false,
                requeue: true,
                cancellationToken: CancellationToken.None);
        }
    }

    private static int? ReadRetryCount(IDictionary<string, object?>? headers)
    {
        if (headers is null || !headers.TryGetValue("x-retry-count", out var value))
        {
            return 0;
        }

        try
        {
            return Math.Max(0, Convert.ToInt32(value, CultureInfo.InvariantCulture));
        }
        catch (Exception exception) when (exception is FormatException or InvalidCastException or OverflowException)
        {
            return null;
        }
    }

    private async Task ConsumeFromTestQueueAsync(CancellationToken stoppingToken)
    {
        await foreach (var adEvent in _testQueue!.ReadAllAsync(stoppingToken))
        {
            await PersistEventAsync(adEvent, stoppingToken);
        }
    }

    private async Task PersistEventAsync(AdEventDto dto, CancellationToken cancellationToken)
    {
        if (!AdEventRules.IsValid(dto, out var validationError))
        {
            throw new InvalidDataException(validationError);
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var isPostgres = dbContext.Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL";
        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            Campaign? campaign;
            if (isPostgres)
            {
                campaign = await dbContext.Campaigns
                    .FromSqlInterpolated(
                        $"SELECT * FROM \"Campaigns\" WHERE \"Id\" = {dto.CampaignId} FOR UPDATE")
                    .SingleOrDefaultAsync(cancellationToken);
            }
            else
            {
                campaign = await dbContext.Campaigns.FindAsync(
                    new object[] { dto.CampaignId },
                    cancellationToken);
            }

            if (await dbContext.AdEvents.AnyAsync(
                    adEvent => adEvent.EventId == dto.EventId,
                    cancellationToken))
            {
                _logger.LogInformation("Ignoring duplicate ad event {EventId}.", dto.EventId);
                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                return;
            }

            if (campaign is null || !campaign.IsActive)
            {
                _logger.LogInformation(
                    "Ignoring ad event for missing or inactive campaign {CampaignId}.",
                    dto.CampaignId);
                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                return;
            }

            var spent = await dbContext.AdEvents
                .Where(adEvent => adEvent.CampaignId == campaign.Id)
                .Select(adEvent => adEvent.Cost)
                .SumAsync(cancellationToken);

            if (dto.Cost > campaign.Budget - spent)
            {
                campaign.IsActive = false;
                await dbContext.SaveChangesAsync(cancellationToken);
                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                _logger.LogWarning(
                    "Campaign {CampaignId} budget exceeded. Paused automatically.",
                    campaign.Id);
                return;
            }

            dbContext.AdEvents.Add(new AdEvent
            {
                EventId = dto.EventId,
                CampaignId = dto.CampaignId,
                EventType = dto.EventType,
                Cost = dto.Cost,
                Timestamp = dto.Timestamp
            });
            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            _logger.LogInformation("Ad event {EventId} persisted.", dto.EventId);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            // The unique EventId index is the final deduplication guard for concurrent deliveries.
            _logger.LogInformation("Ignoring duplicate ad event {EventId}.", dto.EventId);
        }
    }

    private static bool IsUniqueViolation(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException!)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTransientDatabaseFailure(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException!)
        {
            if (current is TimeoutException ||
                current is NpgsqlException { IsTransient: true } ||
                current is PostgresException postgresException &&
                IsTransientPostgresError(postgresException.SqlState))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTransientPostgresError(string sqlState) =>
        sqlState.StartsWith("08", StringComparison.Ordinal) ||
        sqlState.StartsWith("40", StringComparison.Ordinal) ||
        sqlState.StartsWith("53", StringComparison.Ordinal) ||
        sqlState.StartsWith("57", StringComparison.Ordinal) ||
        sqlState.StartsWith("58", StringComparison.Ordinal);
}
