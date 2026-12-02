using AdTrackerApi.Data;
using AdTrackerApi.Models;
using Microsoft.EntityFrameworkCore;

namespace AdTrackerApi.Services;

public class EventProcessorWorker : BackgroundService
{
    private readonly EventQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EventProcessorWorker> _logger;

    public EventProcessorWorker(
        EventQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger<EventProcessorWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<AdEvent>();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));

        var readTask = Task.Run(async () =>
        {
            await foreach (var adEvent in _queue.ReadAllAsync(stoppingToken))
            {
                lock (batch)
                {
                    batch.Add(adEvent);
                }
            }
        }, stoppingToken);

        // Каждые 3 секунды сбрасываем накопленные события в базу одной транзакцией
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            List<AdEvent> eventsToSave;
            lock (batch)
            {
                if (batch.Count == 0) continue;
                eventsToSave = new List<AdEvent>(batch);
                batch.Clear();
            }

            await SaveBatchToDatabaseAsync(eventsToSave, stoppingToken);
        }
    }


    private async Task SaveBatchToDatabaseAsync(List<AdEvent> events, CancellationToken token)
    {
        using var scope = _scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Группируем входящие события по ID кампании
        var eventsByCampaign = events.GroupBy(e => e.CampaignId);

        foreach (var group in eventsByCampaign)
        {
            var campaign = await dbContext.Campaigns.FindAsync(new object[] { group.Key }, token);
            if (campaign == null || !campaign.IsActive) continue;

            // Считаем текущие расходы кампании в базе
            var spentEvents = await dbContext.AdEvents
                .Where(e => e.CampaignId == campaign.Id)
                .Select(e => e.Cost)
                .ToListAsync(token);
            var currentSpent = spentEvents.Sum();

            foreach (var adEvent in group)
            {
                if (currentSpent + adEvent.Cost <= campaign.Budget)
                {
                    dbContext.AdEvents.Add(adEvent);
                    currentSpent += adEvent.Cost;
                }
                else
                {
                    // Бюджет исчерпан — ставим кампанию на паузу и отбрасываем лишние события
                    campaign.IsActive = false;
                    _logger.LogWarning("Campaign {Id} budget exceeded. Paused automatically.", campaign.Id);
                    break;
                }
            }
        }

        await dbContext.SaveChangesAsync(token);
        _logger.LogInformation("Batch processed successfully.");
    }

}