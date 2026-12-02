namespace AdTrackerApi.DTOs;

public sealed class TopCampaignDto
{
    public int CampaignId { get; init; }
    public string CampaignName { get; init; } = string.Empty;
    public int Impressions { get; init; }
    public int Clicks { get; init; }
    public double CtrPercent { get; init; }
}
