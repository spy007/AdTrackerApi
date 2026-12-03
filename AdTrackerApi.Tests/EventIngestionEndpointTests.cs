using System.Net;
using System.Net.Http.Json;
using AdTrackerApi.DTOs;
using AdTrackerApi.Models;

namespace AdTrackerApi.Tests;

public sealed class EventIngestionEndpointTests
{
    [Fact]
    public async Task TrackEvent_PublishesThroughInjectedPublisherAndReturnsAccepted()
    {
        await using var factory = new CampaignsApiFactory();
        await factory.SeedAsync(db =>
            db.Campaigns.Add(new Campaign { Id = 11, Name = "Queued campaign", Budget = 20m }));
        using var client = factory.CreateClient();
        var adEvent = new AdEventDto
        {
            EventId = Guid.NewGuid(),
            CampaignId = 11,
            EventType = "Impression",
            Cost = 1.25m,
            Timestamp = new DateTime(2026, 12, 3, 8, 0, 0, DateTimeKind.Utc)
        };

        var response = await client.PostAsJsonAsync("/api/campaigns/events", adEvent);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var published = Assert.Single(factory.EventPublisher.PublishedEvents);
        Assert.Equal(adEvent.EventId, published.EventId);
        Assert.Equal(adEvent.CampaignId, published.CampaignId);
        Assert.Equal(adEvent.EventType, published.EventType);
        Assert.Equal(adEvent.Cost, published.Cost);
        Assert.Equal(adEvent.Timestamp, published.Timestamp);
    }

    [Fact]
    public async Task TrackEvent_DoesNotPublishInvalidEvent()
    {
        await using var factory = new CampaignsApiFactory();
        await factory.SeedAsync(db =>
            db.Campaigns.Add(new Campaign { Id = 12, Name = "Validation", Budget = 20m }));
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/campaigns/events", new AdEventDto
        {
            EventId = Guid.NewGuid(),
            CampaignId = 12,
            EventType = "Impression",
            Cost = -1m,
            Timestamp = DateTime.UtcNow
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(factory.EventPublisher.PublishedEvents);
    }
}
