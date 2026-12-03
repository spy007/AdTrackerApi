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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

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

    [Fact]
    public async Task GetTop_OrdersCloseRatiosEvenWhenDisplayedCtrIsEqual()
    {
        await using var factory = new CampaignsApiFactory();
        await factory.SeedAsync(db =>
        {
            db.Campaigns.AddRange(
                new Campaign { Id = 1, Name = "One third" },
                new Campaign { Id = 2, Name = "Slightly lower" });
            db.AdEvents.AddRange(
                new AdEvent { CampaignId = 1, EventType = "Click" },
                new AdEvent { CampaignId = 1, EventType = "Impression" },
                new AdEvent { CampaignId = 1, EventType = "Impression" },
                new AdEvent { CampaignId = 1, EventType = "Impression" });

            for (var i = 0; i < 13_333; i++)
            {
                db.AdEvents.Add(new AdEvent
                {
                    CampaignId = 2,
                    EventType = i < 3_333 ? "Click" : "Impression"
                });
            }
        });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/campaigns/top");

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var campaigns = await response.Content.ReadFromJsonAsync<List<TopCampaignDto>>();
        Assert.NotNull(campaigns);
        Assert.Equal(new[] { 1, 2 }, campaigns.Select(campaign => campaign.CampaignId));
        Assert.Equal(campaigns[0].CtrPercent, campaigns[1].CtrPercent);
    }

    [Fact]
    public async Task GetTop_BreaksTrueCtrTiesByCampaignId()
    {
        await using var factory = new CampaignsApiFactory();
        await factory.SeedAsync(db =>
        {
            db.Campaigns.AddRange(
                new Campaign { Id = 8, Name = "Higher ID" },
                new Campaign { Id = 3, Name = "Lower ID" });
            db.AdEvents.AddRange(
                new AdEvent { CampaignId = 8, EventType = "Impression" },
                new AdEvent { CampaignId = 8, EventType = "Impression" },
                new AdEvent { CampaignId = 8, EventType = "Click" },
                new AdEvent { CampaignId = 3, EventType = "Impression" },
                new AdEvent { CampaignId = 3, EventType = "Click" });
        });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/campaigns/top");

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var campaigns = await response.Content.ReadFromJsonAsync<List<TopCampaignDto>>();
        Assert.NotNull(campaigns);
        Assert.Equal(new[] { 3, 8 }, campaigns.Select(campaign => campaign.CampaignId));
    }

    [Fact]
    public async Task GetTop_LimitReturnsHighestRankedCampaigns()
    {
        await using var factory = new CampaignsApiFactory();
        await factory.SeedAsync(db =>
        {
            db.Campaigns.AddRange(
                new Campaign { Id = 1, Name = "No clicks" },
                new Campaign { Id = 2, Name = "Second" },
                new Campaign { Id = 3, Name = "First" });
            db.AdEvents.AddRange(
                new AdEvent { CampaignId = 1, EventType = "Impression" },
                new AdEvent { CampaignId = 2, EventType = "Impression" },
                new AdEvent { CampaignId = 2, EventType = "Click" },
                new AdEvent { CampaignId = 3, EventType = "Impression" },
                new AdEvent { CampaignId = 3, EventType = "Click" },
                new AdEvent { CampaignId = 3, EventType = "Click" });
        });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/campaigns/top?limit=2");

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var campaigns = await response.Content.ReadFromJsonAsync<List<TopCampaignDto>>();
        Assert.NotNull(campaigns);
        Assert.Equal(new[] { 3, 2 }, campaigns.Select(campaign => campaign.CampaignId));
    }
}

internal sealed class CampaignsApiFactory : WebApplicationFactory<CampaignsController>
{
    private readonly string _databaseName = $"campaigns_api_tests_{Guid.NewGuid():N}";
    private readonly string _adminConnectionString;

    public CampaignsApiFactory()
    {
        _adminConnectionString = Environment.GetEnvironmentVariable("ADTRACKER_TEST_POSTGRES")
            ?? "Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres";

        using var connection = new NpgsqlConnection(_adminConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"CREATE DATABASE \"{_databaseName}\"";
        command.ExecuteNonQuery();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IAdEventPublisher>();
            services.AddSingleton<InMemoryAdEventPublisher>();
            services.AddSingleton<IAdEventPublisher>(provider =>
                provider.GetRequiredService<InMemoryAdEventPublisher>());
        });
        var databaseConnectionString = new NpgsqlConnectionStringBuilder(_adminConnectionString)
        {
            Database = _databaseName
        }.ConnectionString;
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = databaseConnectionString
            }));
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

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT pg_terminate_backend(pid)
            FROM pg_stat_activity
            WHERE datname = '{_databaseName}'
              AND pid <> pg_backend_pid()
            """;
        await command.ExecuteNonQueryAsync();
        command.CommandText = $"DROP DATABASE IF EXISTS \"{_databaseName}\"";
        await command.ExecuteNonQueryAsync();
    }
}
