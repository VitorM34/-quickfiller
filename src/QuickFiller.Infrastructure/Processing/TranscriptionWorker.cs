using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using QuickFiller.Application.Abstractions;
using QuickFiller.Domain;

namespace QuickFiller.Infrastructure.Processing;

public sealed class TranscriptionWorker : BackgroundService
{
    private readonly ITranscriptionStore _store;
    private readonly IProcessingQueue _queue;
    private readonly IDocumentExtractor _extractor;
    private readonly ILogger<TranscriptionWorker> _logger;

    public TranscriptionWorker(
        ITranscriptionStore store,
        IProcessingQueue queue,
        IDocumentExtractor extractor,
        ILogger<TranscriptionWorker> logger)
    {
        _store = store;
        _queue = queue;
        _extractor = extractor;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var id in _queue.ReadAllAsync(stoppingToken))
        {
            await ProcessAsync(id, stoppingToken);
        }
    }

    private async Task ProcessAsync(string id, CancellationToken cancellationToken)
    {
        var transcription = await _store.GetAsync(id, cancellationToken);
        var pdf = await _store.GetPdfAsync(id, cancellationToken);
        if (transcription is null || pdf is null)
        {
            _logger.LogWarning("Queued transcription {TranscriptionId} was not found.", id);
            return;
        }

        try
        {
            var value = await _extractor.ExtractAsync(pdf, transcription.Kind, cancellationToken);
            await _store.UpdateAsync(transcription.Complete(value.GetRawText()), cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to process transcription {TranscriptionId}.", id);
            await _store.UpdateAsync(transcription.Fail("Falha ao processar o documento."), cancellationToken);
        }
    }
}
