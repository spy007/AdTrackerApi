using System.Net;
using System.Net.Http.Json;
using AdTrackerApi.Controllers;
using AdTrackerApi.Data;
using AdTrackerApi.DTOs;
using AdTrackerApi.Models;
using AdTrackerApi.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdTrackerApi.Tests;

public sealed class CampaignsTopEndpointTests
{
    [Fact]
    public async Task GetTop_ReturnsOnlyActiveCampaignsOrderedByDescendingCtr()
    {
        await using var factory = new CampaignsApiFactory();
        await factory.SeedAsync(db =>
        {
            db.Campaigns.AddRange(
                new Campaign { Id = 1, Name = "Low CTR", IsActive = true },
                new Campaign { Id = 2, Name = "High CTR", IsActive = true },
                new Campaign { Id = 3, Name = "Inactive best", IsActive = false });
            db.AdEvents.AddRange(
                new AdEvent { CampaignId = 1, EventType = "Impression" },
                new AdEvent { CampaignId = 1, EventType = "Impression" },
                new AdEvent { CampaignId = 1, EventType = "Click" },
                new AdEvent { CampaignId = 2, EventType = "Impression" },
                new AdEvent { CampaignId = 2, EventType = "Click" },
                new AdEvent { CampaignId = 3, EventType = "Impression" },
                new AdEvent { CampaignId = 3, EventType = "Click" });
        });

        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/campaigns/top");

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var campaigns = await response.Content.ReadFromJsonAsync<List<TopCampaignDto>>();
        Assert.NotNull(campaigns);
        Assert.Equal(new[] { 2, 1 }, campaigns.Select(campaign => campaign.CampaignId));
        Assert.Equal(new[] { 100d, 50d }, campaigns.Select(campaign => campaign.CtrPercent));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public async Task GetTop_RejectsLimitsOutsideOneThroughFifty(int limit)
    {
        await using var factory = new CampaignsApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/campaigns/top?limit={limit}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(50, 2)]
    public async Task GetTop_AcceptsLimitsWithinOneThroughFifty(int limit, int expectedCount)
    {
        await using var factory = new CampaignsApiFactory();
        await factory.SeedAsync(db =>
        {
            db.Campaigns.AddRange(
                new Campaign { Id = 1, Name = "First" },
                new Campaign { Id = 2, Name = "Second" });
            db.AdEvents.AddRange(
                new AdEvent { CampaignId = 1, EventType = "Impression" },
                new AdEvent { CampaignId = 2, EventType = "Impression" });
        });
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/campaigns/top?limit={limit}");

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var campaigns = await response.Content.ReadFromJsonAsync<List<TopCampaignDto>>();
        Assert.NotNull(campaigns);
        Assert.Equal(expectedCount, campaigns.Count);
    }

    [Fact]
    public async Task GetTop_IncludesCampaignsWithNoImpressionsAndReturnsZeroCtr()
    {
        await using var factory = new CampaignsApiFactory();
        await factory.SeedAsync(db =>
        {
            db.Campaigns.AddRange(
                new Campaign { Id = 1, Name = "No impressions" },
                new Campaign { Id = 2, Name = "Only clicks" });
            db.AdEvents.AddRange(
                new AdEvent { CampaignId = 1, EventType = "Click" },
                new AdEvent { CampaignId = 2, EventType = "Click" });
        });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/campaigns/top");

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var campaigns = await response.Content.ReadFromJsonAsync<List<TopCampaignDto>>();
        Assert.NotNull(campaigns);
        Assert.Equal(new[] { 1, 2 }, campaigns.Select(campaign => campaign.CampaignId));
        Assert.All(campaigns, campaign =>
        {
            Assert.Equal(0, campaign.Impressions);
            Assert.Equal(0, campaign.CtrPercent);
        });
    }
}

internal sealed class CampaignsApiFactory : WebApplicationFactory<CampaignsController>
{
    private readonly string _databaseName = $"CampaignsApiTests-{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));
            services.RemoveAll<IAdEventPublisher>();
            services.AddSingleton<InMemoryAdEventPublisher>();
            services.AddSingleton<IAdEventPublisher>(provider =>
                provider.GetRequiredService<InMemoryAdEventPublisher>());
        });
        builder.UseEnvironment("Testing");
    }

    public InMemoryAdEventPublisher EventPublisher =>
        Services.GetRequiredService<InMemoryAdEventPublisher>();

    public async Task SeedAsync(Action<AppDbContext> seed)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        seed(db);
        await db.SaveChangesAsync();
    }
}
