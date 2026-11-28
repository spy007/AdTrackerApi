namespace AdTrackerApi.Models;

public class AdEvent
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public string EventType { get; set; } = string.Empty; // "Impression" или "Click"
    public decimal Cost { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}