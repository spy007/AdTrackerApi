using System.Collections.Concurrent;
using AdTrackerApi.DTOs;
using AdTrackerApi.Models;

namespace AdTrackerApi.Services;

// A lightweight in-memory adapter retained for isolated legacy tests. Production is wired to RabbitMQ.
public class EventQueue : IAdEventPublisher
{
    private readonly ConcurrentQueue<AdEventDto> _events = new();
    private readonly SemaphoreSlim _available = new(0);

    public ValueTask EnqueueAsync(AdEvent adEvent)
    {
        ArgumentNullException.ThrowIfNull(adEvent);
        _events.Enqueue(new AdEventDto
        {
            EventId = Guid.NewGuid(),
            CampaignId = adEvent.CampaignId,
            EventType = adEvent.EventType,
            Cost = adEvent.Cost,
            Timestamp = adEvent.Timestamp
        });
        _available.Release();
        return ValueTask.CompletedTask;
    }

    public Task PublishAsync(AdEventDto adEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(adEvent);
        ct.ThrowIfCancellationRequested();
        _events.Enqueue(adEvent);
        _available.Release();
        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<AdEventDto> ReadAllAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (true)
        {
            await _available.WaitAsync(cancellationToken);
            if (_events.TryDequeue(out var adEvent))
            {
                yield return adEvent;
            }
        }
    }
}