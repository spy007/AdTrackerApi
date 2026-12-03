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

        var topCampaigns = await _context.Database
            .SqlQuery<TopCampaignDto>($"""
                WITH event_stats AS (
                    SELECT
                        "CampaignId",
                        (COUNT(*) FILTER (WHERE lower("EventType") = 'impression'))::integer AS "Impressions",
                        (COUNT(*) FILTER (WHERE lower("EventType") = 'click'))::integer AS "Clicks"
                    FROM "AdEvents"
                    GROUP BY "CampaignId"
                ),
                active_campaigns AS (
                    SELECT
                        campaign."Id" AS "CampaignId",
                        campaign."Name" AS "CampaignName",
                        COALESCE(stats."Impressions", 0) AS "Impressions",
                        COALESCE(stats."Clicks", 0) AS "Clicks"
                    FROM "Campaigns" AS campaign
                    LEFT JOIN event_stats AS stats ON campaign."Id" = stats."CampaignId"
                    WHERE campaign."IsActive"
                )
                SELECT
                    campaign."CampaignId",
                    campaign."CampaignName",
                    campaign."Impressions",
                    campaign."Clicks",
                    CASE
                        WHEN campaign."Impressions" > 0
                        THEN round(
                            campaign."Clicks"::numeric * 100 / campaign."Impressions"::numeric,
                            2
                        )::double precision
                        ELSE 0::double precision
                    END AS "CtrPercent"
                FROM active_campaigns AS campaign
                -- Counts are integers; 60 fractional digits distinguish every possible
                -- ratio of two int counts, unlike double precision.
                ORDER BY CASE
                    WHEN campaign."Impressions" > 0
                    THEN campaign."Clicks"::numeric(80, 60)
                        / campaign."Impressions"::numeric(80, 60)
                    ELSE 0::numeric
                END DESC, campaign."CampaignId" ASC
                LIMIT {limit}
                """)
            .ToListAsync(cancellationToken);

        return Ok(topCampaigns);
    }
}