namespace AdTrackerApi.Services;

internal static class EventDeliveryAcknowledgement
{
    public static async Task PersistThenAcknowledgeAsync(
        Func<CancellationToken, Task> persist,
        Func<CancellationToken, Task> acknowledge,
        CancellationToken cancellationToken)
    {
        await persist(cancellationToken);
        await acknowledge(cancellationToken);
    }
}
