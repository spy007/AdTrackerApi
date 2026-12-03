using AdTrackerApi.DTOs;

namespace AdTrackerApi.Services;

public static class AdEventRules
{
    public static bool IsValid(AdEventDto? adEvent, out string error)
    {
        if (adEvent is null)
        {
            error = "An event payload is required.";
            return false;
        }

        if (adEvent.EventId == Guid.Empty)
        {
            error = "EventId must be a non-empty GUID.";
            return false;
        }

        if (adEvent.CampaignId <= 0)
        {
            error = "CampaignId must be positive.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(adEvent.EventType) ||
            (!adEvent.EventType.Equals("Impression", StringComparison.OrdinalIgnoreCase) &&
             !adEvent.EventType.Equals("Click", StringComparison.OrdinalIgnoreCase)))
        {
            error = "EventType must be Impression or Click.";
            return false;
        }

        if (adEvent.Cost < 0)
        {
            error = "Cost cannot be negative.";
            return false;
        }

        if (adEvent.Timestamp == default)
        {
            error = "Timestamp must be a valid event time.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
