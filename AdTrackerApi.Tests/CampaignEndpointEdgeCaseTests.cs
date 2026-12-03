using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AdTrackerApi.DTOs;
using AdTrackerApi.Models;

namespace AdTrackerApi.Tests;

public sealed class CampaignEndpointEdgeCaseTests
{
    [Fact]
    public async Task CreateCampaign_ReturnsCreatedCampaign()
    {
        await using var factory = new CampaignsApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/campaigns", new Campaign
        {
            Name = "New campaign",
            Budget = 25m
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(result.RootElement.TryGetProperty("id", out _));
        Assert.Equal("New campaign", result.RootElement.GetProperty("name").GetString());
        Assert.Equal(25m, result.RootElement.GetProperty("budget").GetDecimal());
        var campaign = await response.Content.ReadFromJsonAsync<Campaign>();
        Assert.NotNull(campaign);
        Assert.True(campaign.Id > 0);
        Assert.Equal("New campaign", campaign.Name);
        Assert.Equal(25m, campaign.Budget);
    }

    [Theory]
    [InlineData(-1, HttpStatusCode.BadRequest)]
    [InlineData(999, HttpStatusCode.NotFound)]
    public async Task TrackEvent_ReturnsValidationOrNotFoundForInvalidCampaignId(
        int campaignId,
        HttpStatusCode expectedStatusCode)
    {
        await using var factory = new CampaignsApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/campaigns/events", new AdEventDto
        {
            EventId = Guid.NewGuid(),
            CampaignId = campaignId,
            EventType = "Impression",
            Timestamp = DateTime.UtcNow
        });

        Assert.Equal(expectedStatusCode, response.StatusCode);
    }

    [Fact]
    public async Task TrackEvent_RejectsInactiveCampaign()
    {
        await using var factory = new CampaignsApiFactory();
        await factory.SeedAsync(db =>
            db.Campaigns.Add(new Campaign { Id = 7, Name = "Paused", IsActive = false }));
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/campaigns/events", new AdEventDto
        {
            EventId = Guid.NewGuid(),
            CampaignId = 7,
            EventType = "Click",
            Timestamp = DateTime.UtcNow
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetStats_ReturnsNotFoundForInvalidCampaignId()
    {
        await using var factory = new CampaignsApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/campaigns/999/stats");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetStats_ReturnsZeroCtrWhenThereAreNoImpressions()
    {
        await using var factory = new CampaignsApiFactory();
        await factory.SeedAsync(db =>
        {
            db.Campaigns.Add(new Campaign { Id = 3, Name = "Clicks only", Budget = 10m });
            db.AdEvents.Add(new AdEvent { CampaignId = 3, EventType = "Click", Cost = 2m });
        });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/campaigns/3/stats");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(0, result.RootElement.GetProperty("impressions").GetInt32());
        Assert.Equal(1, result.RootElement.GetProperty("clicks").GetInt32());
        Assert.Equal(0, result.RootElement.GetProperty("ctrPercent").GetDouble());
    }
}
