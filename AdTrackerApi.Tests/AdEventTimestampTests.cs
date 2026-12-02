using System.Text.Json;
using AdTrackerApi.Models;

namespace AdTrackerApi.Tests;

public sealed class AdEventTimestampTests
{
    [Fact]
    public void Timestamp_ConvertsOffsetInputToEquivalentUtcInstant()
    {
        var adEvent = JsonSerializer.Deserialize<AdEvent>(
            """{"Timestamp":"2026-12-02T12:30:00+02:00"}""");

        Assert.NotNull(adEvent);
        Assert.Equal(new DateTime(2026, 12, 2, 10, 30, 0, DateTimeKind.Utc), adEvent.Timestamp);
        Assert.Equal(DateTimeKind.Utc, adEvent.Timestamp.Kind);
    }

    [Fact]
    public void Timestamp_InterpretsOffsetFreeInputAsUtc()
    {
        var adEvent = JsonSerializer.Deserialize<AdEvent>(
            """{"Timestamp":"2026-12-02T12:30:00"}""");

        Assert.NotNull(adEvent);
        Assert.Equal(new DateTime(2026, 12, 2, 12, 30, 0, DateTimeKind.Utc), adEvent.Timestamp);
        Assert.Equal(DateTimeKind.Utc, adEvent.Timestamp.Kind);
    }
}
