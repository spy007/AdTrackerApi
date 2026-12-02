using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using AdTrackerApi.Controllers;
using AdTrackerApi.Data;
using AdTrackerApi.Models;
using AdTrackerApi.Services;

namespace AdTrackerApi.Tests;

public class CampaignStatsTests
{
    [Fact]
    public async Task GetCampaignStats_CalculatesCtrAndBudgetCorrectly()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: $"TestAdDb-{Guid.NewGuid():N}")
            .Options;

        using var context = new AppDbContext(options);
        var queue = new EventQueue();

        context.Campaigns.Add(new Campaign { Id = 1, Name = "Test Campaign", Budget = 100m, IsActive = true });
        context.AdEvents.AddRange(
            new AdEvent { CampaignId = 1, EventType = "Impression", Cost = 1m },
            new AdEvent { CampaignId = 1, EventType = "Impression", Cost = 1m },
            new AdEvent { CampaignId = 1, EventType = "Impression", Cost = 1m },
            new AdEvent { CampaignId = 1, EventType = "Impression", Cost = 1m },
            new AdEvent { CampaignId = 1, EventType = "Click", Cost = 6m } // 1 click and 4 shows = CTR 25%
        );
        await context.SaveChangesAsync();

        var controller = new CampaignsController(context, queue);

        var actionResult = await controller.GetCampaignStats(1);

        var okResult = Assert.IsType<OkObjectResult>(actionResult);
        var json = System.Text.Json.JsonSerializer.Serialize(okResult.Value);
        
        Assert.Contains("\"CtrPercent\":25", json);
        Assert.Contains("\"RemainingBudget\":90", json);
    }
}
