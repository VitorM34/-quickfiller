using System.Collections.Concurrent;
using QuickFiller.Application.Abstractions;
using QuickFiller.Domain;

namespace QuickFiller.Infrastructure.Persistence;

public sealed class InMemoryTranscriptionStore : ITranscriptionStore
{
    private readonly ConcurrentDictionary<string, StoredTranscription> _items = new();

    public Task SaveNewAsync(Transcription transcription, byte[] pdfBytes, CancellationToken cancellationToken)
    {
        if (!_items.TryAdd(transcription.Id, new StoredTranscription(transcription, pdfBytes)))
        {
            throw new InvalidOperationException($"Transcription '{transcription.Id}' already exists.");
        }

        return Task.CompletedTask;
    }

    public Task<Transcription?> GetAsync(string id, CancellationToken cancellationToken)
    {
        return Task.FromResult(_items.TryGetValue(id, out var stored) ? stored.Transcription : null);
    }

    public Task<byte[]?> GetPdfAsync(string id, CancellationToken cancellationToken)
    {
        return Task.FromResult(_items.TryGetValue(id, out var stored) ? stored.PdfBytes : null);
    }

    public Task UpdateAsync(Transcription transcription, CancellationToken cancellationToken)
    {
        _items.AddOrUpdate(
            transcription.Id,
            _ => throw new InvalidOperationException($"Transcription '{transcription.Id}' was not found."),
            (_, current) => current with { Transcription = transcription });
        return Task.CompletedTask;
    }

    private sealed record StoredTranscription(Transcription Transcription, byte[] PdfBytes);
}
