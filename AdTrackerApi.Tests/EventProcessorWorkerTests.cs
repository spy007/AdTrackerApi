using AdTrackerApi.Data;
using AdTrackerApi.Models;
using AdTrackerApi.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AdTrackerApi.Tests;

public sealed class EventProcessorWorkerTests
{
    [Fact]
    public async Task ProcessesBatchUpToBudgetAndPausesCampaignOnFirstExcessEvent()
    {
        var databaseRoot = new InMemoryDatabaseRoot();
        var databaseName = $"EventProcessorTests-{Guid.NewGuid():N}";
        var services = new ServiceCollection()
            .AddLogging()
            .AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase(databaseName, databaseRoot))
            .BuildServiceProvider();
        await using var provider = services;
        var scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();

        using (var scope = scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Campaigns.Add(new Campaign { Id = 1, Name = "Budget boundary", Budget = 7m });
            await db.SaveChangesAsync();
        }

        var queue = new EventQueue();
        var worker = new EventProcessorWorker(
            queue,
            scopeFactory,
            provider.GetRequiredService<ILogger<EventProcessorWorker>>());
        await worker.StartAsync(CancellationToken.None);

        await queue.EnqueueAsync(new AdEvent { CampaignId = 1, EventType = "Impression", Cost = 4m });
        await queue.EnqueueAsync(new AdEvent { CampaignId = 1, EventType = "Click", Cost = 3m });
        await queue.EnqueueAsync(new AdEvent { CampaignId = 1, EventType = "Click", Cost = 1m });

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            while (!await BatchHasPausedCampaignAtBudget(scopeFactory))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
            }
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        using var finalScope = scopeFactory.CreateScope();
        var finalDb = finalScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var campaign = await finalDb.Campaigns.SingleAsync();
        var events = await finalDb.AdEvents.ToListAsync();

        Assert.False(campaign.IsActive);
        Assert.Equal(2, events.Count);
        Assert.Equal(7m, events.Sum(adEvent => adEvent.Cost));
    }

    private static async Task<bool> BatchHasPausedCampaignAtBudget(IServiceScopeFactory scopeFactory)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var campaign = await db.Campaigns.SingleOrDefaultAsync();
        if (campaign == null)
        {
            return false;
        }

        var totalSpent = await db.AdEvents.SumAsync(adEvent => adEvent.Cost);
        return !campaign.IsActive && totalSpent == campaign.Budget;
    }
}
