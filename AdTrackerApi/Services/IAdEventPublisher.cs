using AdTrackerApi.DTOs;

namespace AdTrackerApi.Services;

public interface IAdEventPublisher
{
    Task PublishAsync(AdEventDto adEvent, CancellationToken ct);
}
