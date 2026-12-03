namespace AdTrackerApi.Models;

public class AdEvent
{
    private DateTime _timestamp = DateTime.UtcNow;

    public int Id { get; set; }
    public Guid EventId { get; set; } = Guid.NewGuid();
    public int CampaignId { get; set; }
    public string EventType { get; set; } = string.Empty; // "Impression" или "Click"
    public decimal Cost { get; set; }

    /// <summary>
    /// The event instant, normalized to UTC. Timestamps without an offset are
    /// interpreted as UTC; timestamps with a local kind are converted to UTC.
    /// </summary>
    public DateTime Timestamp
    {
        get => _timestamp;
        set => _timestamp = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
    }
}