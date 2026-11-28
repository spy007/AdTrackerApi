namespace AdTrackerApi.Models;

public class Campaign
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Budget { get; set; }
    public bool IsActive { get; set; } = true;
}
