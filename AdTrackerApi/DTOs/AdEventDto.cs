namespace AdTrackerApi.DTOs;

public sealed class AdEventDto
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public int CampaignId { get; init; }
    public string EventType { get; init; } = string.Empty;
    public decimal Cost { get; init; }
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}
