using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using AdTrackerApi.Data;
using AdTrackerApi.DTOs;
using AdTrackerApi.Models;
using AdTrackerApi.Services;

namespace AdTrackerApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CampaignsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IAdEventPublisher _eventPublisher;

    public CampaignsController(AppDbContext context, IAdEventPublisher eventPublisher)
    {
        ArgumentNullException.ThrowIfNull(eventPublisher);
        _context = context;
        _eventPublisher = eventPublisher;
    }

    [HttpPost]
    public async Task<ActionResult<Campaign>> CreateCampaign(Campaign campaign)
    {
        _context.Campaigns.Add(campaign);
        await _context.SaveChangesAsync();
        return Ok(campaign);
    }

    [HttpPost("events")]
    public async Task<IActionResult> TrackEvent(
        AdEventDto adEvent,
        CancellationToken cancellationToken)
    {
        if (!AdEventRules.IsValid(adEvent, out var validationError))
        {
            return BadRequest(validationError);
        }

        var campaign = await _context.Campaigns.FindAsync(
            new object[] { adEvent.CampaignId },
            cancellationToken);
        if (campaign == null)
            return NotFound("Campaign not found");

        if (!campaign.IsActive)
            return BadRequest("Campaign is paused or budget exceeded");

        await _eventPublisher.PublishAsync(adEvent, cancellationToken);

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

    [HttpGet("top")]
    [ProducesResponseType(typeof(IReadOnlyList<TopCampaignDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<TopCampaignDto>>> GetTopCampaigns(
        [FromQuery] int limit = 5,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > 50)
        {
            return BadRequest("Limit must be between 1 and 50.");
        }

        var eventStats = _context.AdEvents
            .GroupBy(adEvent => adEvent.CampaignId)
            .Select(group => new
            {
                CampaignId = group.Key,
                Impressions = group.Count(adEvent =>
                    adEvent.EventType.ToLower() == "impression"),
                Clicks = group.Count(adEvent =>
                    adEvent.EventType.ToLower() == "click")
            });

        var campaigns = await (
                from campaign in _context.Campaigns
                where campaign.IsActive
                join stats in eventStats on campaign.Id equals stats.CampaignId into statsGroup
                from stats in statsGroup.DefaultIfEmpty()
                select new
                {
                    campaign.Id,
                    campaign.Name,
                    Impressions = stats == null ? 0 : stats.Impressions,
                    Clicks = stats == null ? 0 : stats.Clicks
                })
            .OrderByDescending(campaign => campaign.Impressions == 0
                ? 0d
                : (double)campaign.Clicks / campaign.Impressions)
            .ThenBy(campaign => campaign.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

        var topCampaigns = campaigns
            .Select(campaign => new TopCampaignDto
            {
                CampaignId = campaign.Id,
                CampaignName = campaign.Name,
                Impressions = campaign.Impressions,
                Clicks = campaign.Clicks,
                CtrPercent = campaign.Impressions == 0
                    ? 0
                    : Math.Round((double)campaign.Clicks / campaign.Impressions * 100, 2)
            })
            .ToList();

        return Ok(topCampaigns);
    }
}