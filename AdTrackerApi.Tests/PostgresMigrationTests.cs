using AdTrackerApi.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AdTrackerApi.Tests;

public sealed class PostgresMigrationTests
{
    [Fact]
    public void InitialMigration_CreatesPostgresTimestampWithTimeZoneAndEventIndex()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=adtracker_tests;Username=postgres;Password=postgres")
            .Options;

        using var context = new AppDbContext(options);
        var script = context.GetService<IMigrator>().GenerateScript();

        Assert.Contains("timestamp with time zone", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IX_AdEvents_CampaignId_EventType", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"AdEvents\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"Campaigns\"", script, StringComparison.Ordinal);
        Assert.Contains("\"EventId\" uuid", script, StringComparison.Ordinal);
        Assert.Contains("gen_random_uuid()", script, StringComparison.Ordinal);
        Assert.Contains("IX_AdEvents_EventId", script, StringComparison.Ordinal);
    }
}
