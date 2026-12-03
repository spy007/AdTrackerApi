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

        if (!_context.Database.IsRelational())
        {
            return Ok(await GetTopCampaignsFromNonRelationalProviderAsync(
                limit,
                cancellationToken));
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

    private async Task<List<TopCampaignDto>> GetTopCampaignsFromNonRelationalProviderAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        var campaigns = await _context.Campaigns
            .AsNoTracking()
            .Where(campaign => campaign.IsActive)
            .Select(campaign => new { campaign.Id, campaign.Name })
            .ToListAsync(cancellationToken);

        var events = await _context.AdEvents
            .AsNoTracking()
            .Select(adEvent => new { adEvent.CampaignId, adEvent.EventType })
            .ToListAsync(cancellationToken);

        var eventStats = events
            .GroupBy(adEvent => adEvent.CampaignId)
            .ToDictionary(
                group => group.Key,
                group => new
                {
                    Impressions = group.Count(adEvent =>
                        string.Equals(
                            adEvent.EventType,
                            "Impression",
                            StringComparison.OrdinalIgnoreCase)),
                    Clicks = group.Count(adEvent =>
                        string.Equals(
                            adEvent.EventType,
                            "Click",
                            StringComparison.OrdinalIgnoreCase))
                });

        return campaigns
            .Select(campaign =>
            {
                eventStats.TryGetValue(campaign.Id, out var stats);
                var impressions = stats?.Impressions ?? 0;
                var clicks = stats?.Clicks ?? 0;

                return new TopCampaignDto
                {
                    CampaignId = campaign.Id,
                    CampaignName = campaign.Name,
                    Impressions = impressions,
                    Clicks = clicks,
                    CtrPercent = impressions > 0
                        ? Math.Round((double)clicks * 100 / impressions, 2, MidpointRounding.AwayFromZero)
                        : 0
                };
            })
            .OrderByDescending(campaign => campaign.Impressions > 0
                ? (decimal)campaign.Clicks / campaign.Impressions
                : 0m)
            .ThenBy(campaign => campaign.CampaignId)
            .Take(limit)
            .ToList();
    }
}