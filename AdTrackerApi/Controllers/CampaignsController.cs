using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using AdTrackerApi.Data;
using AdTrackerApi.Models;
using EventQueue = AdTrackerApi.Services.EventQueue;

namespace AdTrackerApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CampaignsController : ControllerBase
{
    private readonly AppDbContext _context;
     private readonly EventQueue _eventQueue;

    public CampaignsController(AppDbContext context, EventQueue eventQueue)
    {
        ArgumentNullException.ThrowIfNull(eventQueue);
        _context = context;
        _eventQueue = eventQueue;
    }

    [HttpPost]
    public async Task<ActionResult<Campaign>> CreateCampaign(Campaign campaign)
    {
        _context.Campaigns.Add(campaign);
        await _context.SaveChangesAsync();
        return Ok(campaign);
    }

    [HttpPost("events")]
    public async Task<IActionResult> TrackEvent(AdEvent adEvent)
    {
        var campaign = await _context.Campaigns.FindAsync(adEvent.CampaignId);
        if (campaign == null)
            return NotFound("Campaign not found");

        if (!campaign.IsActive)
            return BadRequest("Campaign is paused or budget exceeded");

        await _eventQueue.EnqueueAsync(adEvent);

        return Accepted(new { Status = "Queued for processing" });
    }

    [HttpGet("{id}/stats")]
    public async Task<IActionResult> GetCampaignStats(int id)
    {
        var campaign = await _context.Campaigns.FindAsync(id);
        if (campaign == null)
            return NotFound("Campaign not found");

        // Делаем выборку событий из базы
        var events = await _context.AdEvents
            .Where(e => e.CampaignId == id)
            .ToListAsync();

        var impressions = events.Count(e => e.EventType.Equals("Impression", StringComparison.OrdinalIgnoreCase));
        var clicks = events.Count(e => e.EventType.Equals("Click", StringComparison.OrdinalIgnoreCase));
        var totalSpent = events.Sum(e => e.Cost);

        double ctr = impressions > 0 ? Math.Round((double)clicks / impressions * 100, 2) : 0;

        return Ok(new
        {
            CampaignId = campaign.Id,
            CampaignName = campaign.Name,
            IsActive = campaign.IsActive,
            Budget = campaign.Budget,
            TotalSpent = totalSpent,
            RemainingBudget = campaign.Budget - totalSpent,
            Impressions = impressions,
            Clicks = clicks,
            CtrPercent = ctr
        });
    }
}