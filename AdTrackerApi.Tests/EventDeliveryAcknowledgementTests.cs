using AdTrackerApi.Services;

namespace AdTrackerApi.Tests;

public sealed class EventDeliveryAcknowledgementTests
{
    [Fact]
    public async Task AcknowledgesOnlyAfterPersistenceCompletes()
    {
        var isPersisted = false;
        var wasAcknowledged = false;

        await EventDeliveryAcknowledgement.PersistThenAcknowledgeAsync(
            _ =>
            {
                isPersisted = true;
                return Task.CompletedTask;
            },
            _ =>
            {
                Assert.True(isPersisted);
                wasAcknowledged = true;
                return Task.CompletedTask;
            },
            CancellationToken.None);

        Assert.True(wasAcknowledged);
    }

    [Fact]
    public async Task DoesNotAcknowledgeWhenPersistenceFails()
    {
        var wasAcknowledged = false;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            EventDeliveryAcknowledgement.PersistThenAcknowledgeAsync(
                _ => throw new InvalidOperationException("Persistence failed."),
                _ =>
                {
                    wasAcknowledged = true;
                    return Task.CompletedTask;
                },
                CancellationToken.None));

        Assert.False(wasAcknowledged);
    }
}
