using System.Collections.Concurrent;
using AdTrackerApi.DTOs;

namespace AdTrackerApi.Services;

/// <summary>
/// In-memory publisher for isolated tests that replace the production RabbitMQ registration.
/// </summary>
public sealed class InMemoryAdEventPublisher : IAdEventPublisher
{
    private readonly ConcurrentQueue<AdEventDto> _publishedEvents = new();

    public IReadOnlyCollection<AdEventDto> PublishedEvents => _publishedEvents.ToArray();

    public Task PublishAsync(AdEventDto adEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(adEvent);
        ct.ThrowIfCancellationRequested();
        _publishedEvents.Enqueue(adEvent);
        return Task.CompletedTask;
    }
}
