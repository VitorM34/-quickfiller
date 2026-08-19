using System.Threading.Channels;
using QuickFiller.Application.Abstractions;

namespace QuickFiller.Infrastructure.Processing;

public sealed class ChannelProcessingQueue : IProcessingQueue
{
    private readonly Channel<string> _channel = Channel.CreateUnbounded<string>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

    public ValueTask EnqueueAsync(string transcriptionId, CancellationToken cancellationToken) =>
        _channel.Writer.WriteAsync(transcriptionId, cancellationToken);

    public IAsyncEnumerable<string> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}
