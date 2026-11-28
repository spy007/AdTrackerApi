using System.Threading.Channels;
using AdTrackerApi.Models;

namespace AdTrackerApi.Services;

public class EventQueue
{
    private readonly Channel<AdEvent> _channel = Channel.CreateUnbounded<AdEvent>();

    public async ValueTask EnqueueAsync(AdEvent adEvent)
    {
        await _channel.Writer.WriteAsync(adEvent);
    }

    public IAsyncEnumerable<AdEvent> ReadAllAsync(CancellationToken cancellationToken)
    {
        return _channel.Reader.ReadAllAsync(cancellationToken);
    }
}